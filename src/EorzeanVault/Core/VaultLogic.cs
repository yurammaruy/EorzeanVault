using System;
using System.Collections.Generic;
using System.Linq;

namespace EorzeanVault.Core;

public sealed record Location(
    StorageSource Source, ulong OwnerId, int Container, int Slot, int Quantity, int Spiritbond = 0)
{
    public bool FullySpiritbonded => Spiritbond >= 10000;
}

public sealed record VaultEntry(uint ItemId, bool Hq, bool Collectable, int Quantity, IReadOnlyList<Location> Locations);

/// <summary>Stacks of one item that could be merged to free slots.</summary>
public sealed record MergeSuggestion(VaultEntry Entry, int CurrentStacks, int NeededStacks)
{
    public int FreedSlots => CurrentStacks - NeededStacks;
}

public sealed record SourceSummary(StorageSource Source, ulong OwnerId, int Used, int Capacity, DateTime UpdatedUtc);

public sealed record Panel(StorageSource Source, ulong OwnerId);

public static class VaultLogic
{
    /// <summary>Storage the game only opens at a summoning bell or a house.</summary>
    public static bool IsRemote(StorageSource source) =>
        source is StorageSource.RetainerInventory or StorageSource.RetainerEquipment or StorageSource.Storeroom;

    /// <summary>The second tab also shows the bags, to drag items to and from them.</summary>
    public static bool ShownInTab(StorageSource source, bool remoteTab) =>
        remoteTab ? IsRemote(source) || source == StorageSource.Inventory : !IsRemote(source);

    /// <summary>
    /// Every storage the character has, read or not: one panel each, and one per retainer and house.
    /// </summary>
    public static List<Panel> Panels(CharacterVault vault)
    {
        var panels = new List<Panel>();
        foreach (var source in Enum.GetValues<StorageSource>())
        {
            if (source == StorageSource.RetainerEquipment)
                continue;

            var owners = vault.Containers.Values.Where(c => c.Source == source).Select(c => c.OwnerId);
            if (source == StorageSource.RetainerInventory)
                owners = owners.Concat(vault.RetainerNames.Keys);

            var list = owners.Distinct().Order().ToList();
            if (source == StorageSource.PremiumSaddlebag && list.Count == 0 && !vault.HasPremiumSaddlebag)
                continue;

            if (list.Count == 0)
                list.Add(0);

            panels.AddRange(list.Select(owner => new Panel(source, owner)));
        }

        return panels;
    }

    /// <summary>
    /// The game reports some containers as loaded and empty before it has fetched them, so an
    /// empty reading only counts while that storage's window is open.
    /// </summary>
    public static bool IsTrustworthy(ContainerSnapshot reading, bool windowOpen) =>
        windowOpen || reading.Items.Count > 0;

    /// <summary>Stores a fresh reading. Returns true when the contents changed.</summary>
    public static bool Apply(CharacterVault vault, ContainerSnapshot fresh)
    {
        var key = CharacterVault.Key(fresh.OwnerId, fresh.Container);
        var changed = !vault.Containers.TryGetValue(key, out var old)
                      || old.Capacity != fresh.Capacity
                      || !old.Items.SequenceEqual(fresh.Items);
        vault.Containers[key] = fresh;
        return changed;
    }

    /// <summary>
    /// Flattens the snapshots into entries. With <paramref name="combine"/>, identical items
    /// (same id and quality) become a single entry; otherwise there is one entry per slot.
    /// </summary>
    public static List<VaultEntry> Build(
        CharacterVault vault, Func<ContainerSnapshot, bool> include, bool combine, Func<ItemStack, bool>? keep = null)
    {
        var slots = vault.Containers.Values
            .Where(include)
            .SelectMany(c => c.Items.Where(i => keep == null || keep(i)).Select(i =>
                (Item: i, Location: new Location(c.Source, c.OwnerId, c.Container, i.Slot, i.Quantity, i.Spiritbond))));

        if (!combine)
        {
            return slots
                .Select(s => new VaultEntry(s.Item.ItemId, s.Item.Hq, s.Item.Collectable, s.Item.Quantity, [s.Location]))
                .ToList();
        }

        return slots
            .GroupBy(s => (s.Item.ItemId, s.Item.Hq, s.Item.Collectable))
            .Select(g => new VaultEntry(
                g.Key.ItemId,
                g.Key.Hq,
                g.Key.Collectable,
                g.Sum(s => s.Item.Quantity),
                g.Select(s => s.Location).ToList()))
            .ToList();
    }

    public static List<MergeSuggestion> FindMerges(IEnumerable<VaultEntry> combined, Func<uint, int> stackSize)
    {
        var result = new List<MergeSuggestion>();
        foreach (var entry in combined)
        {
            var size = stackSize(entry.ItemId);
            if (size <= 1 || entry.Collectable || entry.Locations.Count < 2)
                continue;

            var needed = (entry.Quantity + size - 1) / size;
            if (needed < entry.Locations.Count)
                result.Add(new MergeSuggestion(entry, entry.Locations.Count, needed));
        }

        return result.OrderByDescending(s => s.FreedSlots).ThenBy(s => s.Entry.ItemId).ToList();
    }

    public static List<SourceSummary> Summarize(CharacterVault vault) =>
        vault.Containers.Values
            .GroupBy(c => (c.Source, c.OwnerId))
            .Select(g => new SourceSummary(
                g.Key.Source,
                g.Key.OwnerId,
                g.Sum(c => c.Items.Count),
                g.Sum(c => c.Capacity),
                g.Min(c => c.UpdatedUtc)))
            .OrderBy(s => s.Source)
            .ThenBy(s => s.OwnerId)
            .ToList();

    /// <summary>Slots used and available in everything read so far that belongs to one tab.</summary>
    public static (int Used, int Capacity) Slots(CharacterVault vault, bool remote)
    {
        var mine = Summarize(vault)
            .Where(s => s.Source != StorageSource.RetainerEquipment && IsRemote(s.Source) == remote)
            .ToList();
        return (mine.Sum(s => s.Used), mine.Sum(s => s.Capacity));
    }

    public static void Forget(CharacterVault vault, StorageSource source, ulong ownerId)
    {
        var keys = vault.Containers
            .Where(p => p.Value.Source == source && p.Value.OwnerId == ownerId)
            .Select(p => p.Key)
            .ToList();
        foreach (var key in keys)
            vault.Containers.Remove(key);
    }
}
