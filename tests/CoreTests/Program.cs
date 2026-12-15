// Plain console checks for the game-independent logic: dotnet run
using System;
using System.IO;
using System.Linq;
using EorzeanVault.Core;

var failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    if (!ok) failures++;
}

ContainerSnapshot Snap(StorageSource source, ulong owner, int container, params ItemStack[] items) =>
    new() { Source = source, OwnerId = owner, Container = container, Capacity = 35, UpdatedUtc = DateTime.UtcNow, Items = [.. items] };

var vault = new CharacterVault();
Check(VaultLogic.Apply(vault, Snap(StorageSource.Inventory, 0, 0, new ItemStack(5, false, false, 400, 0))), "new reading is a change");
Check(!VaultLogic.Apply(vault, Snap(StorageSource.Inventory, 0, 0, new ItemStack(5, false, false, 400, 0))), "same reading is not a change");
VaultLogic.Apply(vault, Snap(StorageSource.RetainerInventory, 11, 10000, new ItemStack(5, false, false, 300, 2), new ItemStack(5, true, false, 1, 3)));
VaultLogic.Apply(vault, Snap(StorageSource.RetainerInventory, 22, 10000, new ItemStack(5, false, false, 200, 0)));
Check(vault.Containers.Count == 3, "two retainers do not overwrite each other");

var combined = VaultLogic.Build(vault, _ => true, true);
Check(combined.Count == 2, "HQ stays separate from NQ");
Check(combined.Single(e => !e.Hq).Quantity == 900, "quantities are summed");
Check(VaultLogic.Build(vault, _ => true, false).Count == 4, "uncombined view keeps one entry per slot");
Check(VaultLogic.Build(vault, c => c.OwnerId != 11, true).Single().Quantity == 600, "hidden sources are left out");

var merge = VaultLogic.FindMerges(combined, _ => 999).Single();
Check(merge is { CurrentStacks: 3, NeededStacks: 1, FreedSlots: 2 }, "900 in three stacks fits in one");
Check(VaultLogic.FindMerges(combined, _ => 1).Count == 0, "non-stackable items are never suggested");
Check(VaultLogic.FindMerges(combined, _ => 300).Count == 0, "no suggestion when stacks are already minimal");

var summary = VaultLogic.Summarize(vault).Single(s => s.OwnerId == 11);
Check(summary is { Used: 2, Capacity: 35 }, "slot usage per source");

var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
var store = new VaultStore(dir);
vault.RetainerNames[11] = "Momo";
store.Save(1, vault);
var loaded = store.Load(1);
Check(loaded.Containers.Count == 3 && loaded.RetainerNames[11] == "Momo", "save and load round trip");
Check(!VaultLogic.Apply(loaded, Snap(StorageSource.Inventory, 0, 0, new ItemStack(5, false, false, 400, 0))), "loaded data compares equal");
Check(store.Load(2).Containers.Count == 0, "other character starts empty");
File.WriteAllText(Path.Combine(dir, $"vault-{3:X16}.json"), "{broken");
Check(store.Load(3).Containers.Count == 0 && Directory.GetFiles(dir, "*.broken").Length == 1, "damaged file is kept aside");
VaultLogic.Forget(loaded, StorageSource.RetainerInventory, 22);
Check(loaded.Containers.Count == 2, "forget removes one retainer");
var gear = new ItemTraits(1, 3201, FurnishingKind.None);
var chair = new ItemTraits(1, null, FurnishingKind.Indoor);
var potion = new ItemTraits(999, null, FurnishingKind.None);
Check(MoveRules.Targets(StorageSource.Inventory, potion, true).SequenceEqual(
    [StorageSource.Saddlebag, StorageSource.PremiumSaddlebag, StorageSource.RetainerInventory]), "plain item: no armoury, no storeroom");
Check(MoveRules.Targets(StorageSource.Inventory, gear, true).Contains(StorageSource.Armoury), "gear can go to the armoury");
Check(MoveRules.Targets(StorageSource.Inventory, chair, true).Contains(StorageSource.Storeroom), "decorations can go to the storeroom");
Check(!MoveRules.Targets(StorageSource.Inventory, chair, false).Contains(StorageSource.Storeroom), "storeroom moves can be off");
Check(MoveRules.Targets(StorageSource.Storeroom, chair, false).Count == 0, "nothing leaves the storeroom while off");
Check(MoveRules.Targets(StorageSource.RetainerInventory, gear, true).SequenceEqual([StorageSource.Inventory]), "retainer items only come back to the bags");
Check(MoveRules.Targets(StorageSource.RetainerEquipment, gear, true).Count == 0, "retainer equipment is not moved");

var wanted = new SlotState(0, 0, 5, false, false, 10);
SlotState[] slots = [new(1, 0, 0, false, false, 0), new(1, 1, 5, true, false, 1), new(1, 2, 5, false, false, 999), new(1, 3, 5, false, false, 50)];
Check(MoveRules.PickSlot(slots, wanted, 999)!.Slot == 3, "partial stack of the same item first");
Check(MoveRules.PickSlot(slots[..3], wanted, 999)!.Slot == 0, "otherwise an empty slot");
Check(MoveRules.PickSlot(slots[1..3], wanted, 999) == null, "full destination is rejected");
Check(MoveRules.HasLeft(wanted, wanted with { Quantity = 4 }) && MoveRules.HasLeft(wanted, wanted with { ItemId = 0 }), "partial or full move is detected");
Check(!MoveRules.HasLeft(wanted, wanted), "unchanged slot is not a move");
var fresh = new CharacterVault { RetainerNames = { [11] = "Momo", [22] = "Kiki" } };
var panels = VaultLogic.Panels(fresh);
Check(panels.Count(p => p.Source == StorageSource.RetainerInventory) == 2, "one panel per retainer before any is read");
Check(panels.Any(p => p.Source == StorageSource.Saddlebag) && panels.All(p => p.Source != StorageSource.PremiumSaddlebag), "premium panel only for subscribers");
fresh.HasPremiumSaddlebag = true;
Check(VaultLogic.Panels(fresh).Any(p => p.Source == StorageSource.PremiumSaddlebag), "subscriber gets the premium panel");
var unread = Snap(StorageSource.Saddlebag, 0, 4000);
Check(!VaultLogic.IsTrustworthy(unread, false), "empty reading with the window closed is ignored");
Check(VaultLogic.IsTrustworthy(unread, true), "empty reading with the window open counts");
Check(VaultLogic.IsTrustworthy(Snap(StorageSource.Saddlebag, 0, 4000, new ItemStack(5, false, false, 1, 0)), false), "a reading with items counts");
var old = new CharacterVault { RetainerNames = { [11] = "Momo" } };
VaultLogic.Apply(old, Snap(StorageSource.RetainerEquipment, 11, 11000, new ItemStack(9, false, false, 1, 0)));
VaultLogic.Apply(old, Snap(StorageSource.Storeroom, 77, 27001, new ItemStack(8, false, false, 1, 0)));
var oldStore = new VaultStore(dir);
oldStore.Save(4, old);
var cleaned = oldStore.Load(4);
Check(cleaned.Containers.Values.Single().Source == StorageSource.Storeroom, "saved retainer gear is dropped, the rest stays");
Check(VaultLogic.Panels(cleaned).All(p => p.Source != StorageSource.RetainerEquipment), "no retainer gear panel");
var all = Enum.GetValues<StorageSource>();
Check(all.Where(s => VaultLogic.ShownInTab(s, false)).SequenceEqual(
    [StorageSource.Inventory, StorageSource.Armoury, StorageSource.Saddlebag, StorageSource.PremiumSaddlebag]), "main tab only has what opens anywhere");
Check(VaultLogic.ShownInTab(StorageSource.Inventory, true) && VaultLogic.ShownInTab(StorageSource.Storeroom, true)
    && !VaultLogic.ShownInTab(StorageSource.Saddlebag, true), "second tab has bags, retainers and storeroom");
var mv = new CharacterVault();
var hqKey = Marks.Key(5, true);
Check(hqKey != Marks.Key(5, false), "quality is part of the mark key");
Marks.Toggle(mv, 5, false, ItemMark.Sell);
Marks.Toggle(mv, 5, false, ItemMark.Trash);
Check(Marks.Of(mv, 5, false) == ItemMark.Trash, "sell, seals and trash exclude each other");
Marks.Toggle(mv, 5, false, ItemMark.Extract);
Check(Marks.Of(mv, 5, false) == (ItemMark.Trash | ItemMark.Extract), "extract combines with disposal");
Marks.Toggle(mv, 5, false, ItemMark.Trash);
Marks.Toggle(mv, 5, false, ItemMark.Extract);
Check(mv.Marks.Count == 0, "unmarking everything removes the entry");
Marks.Toggle(mv, 7, false, ItemMark.Trash);
Marks.Toggle(mv, 8, false, ItemMark.Extract);
Marks.Toggle(mv, 9, false, ItemMark.Extract);
VaultLogic.Apply(mv, Snap(StorageSource.Inventory, 0, 1,
    new ItemStack(7, false, false, 1, 0), new ItemStack(8, false, false, 1, 1, 10000), new ItemStack(9, false, false, 1, 2, 5000)));
VaultLogic.Apply(mv, Snap(StorageSource.Saddlebag, 0, 2, new ItemStack(7, false, false, 1, 0)));
Check(Marks.Targets(mv, ItemMark.Trash, _ => false).Count == 2, "trash reaches bags and saddlebag");
Marks.Toggle(mv, 7, false, ItemMark.Trash);
Marks.Toggle(mv, 7, false, ItemMark.Sell);
Check(Marks.Targets(mv, ItemMark.Sell, _ => false).Count == 2, "selling also reaches the saddlebag");
Marks.Toggle(mv, 7, false, ItemMark.Sell);
Marks.Toggle(mv, 7, false, ItemMark.Trash);
Check(Marks.Targets(mv, ItemMark.Trash, id => id == 7).Count == 0, "gear set items are never trashed");
var ext = Marks.Targets(mv, ItemMark.Extract, _ => false);
Check(ext.Count == 1 && ext[0].ItemId == 8, "extract needs full spiritbond");
Check(!Marks.Allowed(new ItemStack(7, false, false, 1, 0, 0, true), ItemMark.Trash, _ => false), "melded items are not disposed of");
Check(VaultLogic.Slots(mv, false) == (2, 20003) || VaultLogic.Slots(mv, false).Used == 4, "tab slot totals count the bags");
var av = new CharacterVault();
VaultLogic.Apply(av, Snap(StorageSource.Inventory, 0, 1, new ItemStack(30, false, false, 5, 0), new ItemStack(31, false, false, 1, 1, 10000), new ItemStack(32, false, false, 1, 2, 2000)));
Check(Marks.AutoTrash(av, id => id == 30) && Marks.Of(av, 30, false) == ItemMark.Trash, "loot is auto-marked as trash");
Marks.Toggle(av, 30, false, ItemMark.Trash);
Check(!Marks.AutoTrash(av, id => id == 30) && Marks.Of(av, 30, false) == ItemMark.None, "an unmarked item is not marked again");
Check(Marks.MarkReady(av, _ => true) == 1 && Marks.Of(av, 31, false) == ItemMark.Extract && Marks.Count(av, ItemMark.Extract) == 1, "only 100% items are marked ready");
var sv = new CharacterVault();
VaultLogic.Apply(sv, Snap(StorageSource.Armoury, 0, 3, new ItemStack(40, false, false, 1, 0, 0, false, true), new ItemStack(41, false, false, 1, 1)));
Check(VaultLogic.Build(sv, _ => true, false, i => !i.GearSet).Single().ItemId == 41, "gear set pieces can be left out of a panel");
Check(VaultLogic.Build(sv, _ => true, false).Count == 2, "and are kept otherwise");
Directory.Delete(dir, true);
return failures;
