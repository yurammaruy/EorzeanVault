using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace EorzeanVault.Game;

/// <summary>Reads the containers the game currently has in memory.</summary>
public sealed unsafe class Scanner(ICondition condition, IGameGui gameGui)
{
    internal static readonly InventoryType[] Inventory =
    [
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4,
    ];

    private static readonly InventoryType[] Armoury =
    [
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead,
        InventoryType.ArmoryBody, InventoryType.ArmoryHands, InventoryType.ArmoryWaist,
        InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar,
        InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
        InventoryType.ArmorySoulCrystal,
    ];

    internal static readonly InventoryType[] Saddlebag = [InventoryType.SaddleBag1, InventoryType.SaddleBag2];

    internal static readonly InventoryType[] PremiumSaddlebag =
    [
        InventoryType.PremiumSaddleBag1, InventoryType.PremiumSaddleBag2,
    ];

    internal static readonly InventoryType[] RetainerPages =
    [
        InventoryType.RetainerPage1, InventoryType.RetainerPage2, InventoryType.RetainerPage3,
        InventoryType.RetainerPage4, InventoryType.RetainerPage5, InventoryType.RetainerPage6,
        InventoryType.RetainerPage7,
    ];

    internal static readonly InventoryType[] IndoorStoreroom =
    [
        InventoryType.HousingInteriorStoreroom1, InventoryType.HousingInteriorStoreroom2,
        InventoryType.HousingInteriorStoreroom3, InventoryType.HousingInteriorStoreroom4,
        InventoryType.HousingInteriorStoreroom5, InventoryType.HousingInteriorStoreroom6,
        InventoryType.HousingInteriorStoreroom7, InventoryType.HousingInteriorStoreroom8,
        InventoryType.HousingInteriorStoreroom9, InventoryType.HousingInteriorStoreroom10,
        InventoryType.HousingInteriorStoreroom11,
    ];

    internal static readonly InventoryType[] OutdoorStoreroom =
    [
        InventoryType.HousingExteriorStoreroom, InventoryType.HousingExteriorStoreroom2,
    ];

    internal static readonly string[] RetainerWindows =
        ["InventoryRetainer", "InventoryRetainerLarge"];

    private int saddlebagSeen;

    /// <summary>Updates the vault with everything readable right now. Returns true if it changed.</summary>
    public bool Scan(CharacterVault vault)
    {
        var changed = Read(vault, StorageSource.Inventory, 0, Inventory, true);
        changed |= Read(vault, StorageSource.Armoury, 0, Armoury, true, NativeUi.GearSetItems());
        // The window has to be up for a moment before an empty saddlebag can be believed.
        saddlebagSeen = AnyVisible(["InventoryBuddy"]) ? saddlebagSeen + 1 : 0;
        var saddlebagOpen = saddlebagSeen > 1;
        changed |= Read(vault, StorageSource.Saddlebag, 0, Saddlebag, saddlebagOpen);

        var player = PlayerState.Instance();
        if (player != null && player->HasPremiumSaddlebag)
        {
            changed |= !vault.HasPremiumSaddlebag;
            vault.HasPremiumSaddlebag = true;
            changed |= Read(vault, StorageSource.PremiumSaddlebag, 0, PremiumSaddlebag, saddlebagOpen);
        }

        changed |= ListRetainers(vault);

        changed |= ScanRetainer(vault);
        changed |= ScanStoreroom(vault);
        return changed;
    }

    /// <summary>Retainer whose window is on screen, or null.</summary>
    internal ulong? ActiveRetainer()
    {
        // Retainer containers are only trusted while that retainer's window is on screen,
        // otherwise they may still hold the previous retainer's items.
        if (!condition[ConditionFlag.OccupiedSummoningBell] || !AnyVisible(RetainerWindows))
            return null;

        var manager = RetainerManager.Instance();
        return manager == null || manager->LastSelectedRetainerId == 0 ? null : manager->LastSelectedRetainerId;
    }

    internal bool IsIndoors
    {
        get
        {
            var housing = HousingManager.Instance();
            return housing != null && housing->IsInside();
        }
    }

    /// <summary>House the character is inside of, or standing on the plot of.</summary>
    internal ulong? CurrentHouse()
    {
        var housing = HousingManager.Instance();
        if (housing == null)
            return null;

        var house = housing->IsInside() ? housing->GetCurrentIndoorHouseId() : housing->GetCurrentHouseId();
        return house.Id == 0 || house.Id == ulong.MaxValue ? null : house.Id;
    }

    /// <summary>Names every retainer once the game has the list, even before their items are read.</summary>
    private static bool ListRetainers(CharacterVault vault)
    {
        var manager = RetainerManager.Instance();
        if (manager == null || !manager->IsReady)
            return false;

        var changed = false;
        for (uint index = 0; index < manager->GetRetainerCount(); index++)
        {
            var retainer = manager->GetRetainerBySortedIndex(index);
            if (retainer == null || retainer->RetainerId == 0)
                continue;

            var id = retainer->RetainerId;
            var name = retainer->NameString;
            int count = retainer->ItemCount;
            if (vault.RetainerNames.GetValueOrDefault(id) != name
                || vault.RetainerItemCounts.GetValueOrDefault(id, -1) != count)
            {
                vault.RetainerNames[id] = name;
                vault.RetainerItemCounts[id] = count;
                changed = true;
            }
        }

        return changed;
    }

    private bool ScanRetainer(CharacterVault vault)
    {
        if (ActiveRetainer() is not { } id)
            return false;

        var changed = false;
        foreach (ref var retainer in RetainerManager.Instance()->Retainers)
        {
            if (retainer.RetainerId != id)
                continue;

            var name = retainer.NameString;
            if (!vault.RetainerNames.TryGetValue(id, out var known) || known != name)
            {
                vault.RetainerNames[id] = name;
                changed = true;
            }
        }

        changed |= Read(vault, StorageSource.RetainerInventory, id, RetainerPages, true);
        return changed;
    }

    private bool ScanStoreroom(CharacterVault vault) =>
        CurrentHouse() is { } house
        && Read(
            vault,
            StorageSource.Storeroom,
            house,
            IsIndoors ? IndoorStoreroom : OutdoorStoreroom,
            AnyVisible(["HousingGoods"]));

    internal bool AnyVisible(IEnumerable<string> windows)
    {
        foreach (var window in windows)
        {
            var addon = gameGui.GetAddonByName(window);
            if (!addon.IsNull && addon.IsVisible)
                return true;
        }

        return false;
    }

    internal static ItemStack Stack(InventoryItem* item, int index, HashSet<uint>? sets = null)
    {
        var collectable = item->Flags.HasFlag(InventoryItem.ItemFlags.Collectable);
        return new ItemStack(
            item->ItemId,
            item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality),
            collectable,
            item->Quantity,
            index,
            collectable ? 0 : item->SpiritbondOrCollectability,
            item->GetMateriaId(0) != 0,
            sets != null && sets.Contains(item->ItemId));
    }

    private static bool Read(
        CharacterVault vault, StorageSource source, ulong owner, InventoryType[] types, bool windowOpen,
        HashSet<uint>? sets = null)
    {
        var manager = InventoryManager.Instance();
        if (manager == null)
            return false;

        var changed = false;
        foreach (var type in types)
        {
            var container = manager->GetInventoryContainer(type);
            if (container == null || !container->IsLoaded)
                continue; // keep the cached copy

            var snapshot = new ContainerSnapshot
            {
                Source = source,
                OwnerId = owner,
                Container = (int)type,
                Capacity = container->Size,
                UpdatedUtc = DateTime.UtcNow,
            };

            for (var index = 0; index < container->Size; index++)
            {
                var item = container->GetInventorySlot(index);
                if (item == null || item->IsSymbolic || item->ItemId == 0 || item->Quantity <= 0)
                    continue;

                snapshot.Items.Add(Stack(item, index, sets));
            }

            if (VaultLogic.IsTrustworthy(snapshot, windowOpen))
                changed |= VaultLogic.Apply(vault, snapshot);
        }

        return changed;
    }
}
