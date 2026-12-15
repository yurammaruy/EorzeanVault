using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace EorzeanVault.Game;

public sealed record ItemInfo(string Name, string Category, uint CategoryId, uint Icon, int StackSize, int ItemLevel);

/// <summary>Which marks make sense for an item.</summary>
public sealed record ItemRules(bool Sellable, bool SealsEligible, bool Discardable, bool Extractable);

/// <summary>Item data from the game files, in the chosen game language.</summary>
public sealed class ItemCatalog(IDataManager data)
{
    private readonly Dictionary<uint, ItemInfo> cache = [];
    private ClientLanguage language = data.Language;
    private Dictionary<uint, FurnishingKind>? furnishings;

    public ItemTraits Traits(uint itemId)
    {
        var sheet = data.GetExcelSheet<Item>();
        if (!sheet.TryGetRow(itemId, out var row))
            return new ItemTraits(1, null, FurnishingKind.None);

        furnishings ??= LoadFurnishings();
        return new ItemTraits(
            (int)row.StackSize,
            ArmouryContainer(row),
            furnishings.GetValueOrDefault(itemId, FurnishingKind.None));
    }

    private static readonly HashSet<string> LootCategories =
        ["Stone", "Metal", "Lumber", "Cloth", "Leather", "Bone", "Reagent"];

    private readonly Dictionary<uint, bool> drops = [];
    private HashSet<uint>? gathered;
    private HashSet<uint>? crafted;

    /// <summary>
    /// Plain crafting materials that cannot be gathered or crafted, which is what monster loot is.
    /// The game files have no drop table, so this is a best guess.
    /// </summary>
    public bool IsCommonDrop(uint itemId) =>
        drops.TryGetValue(itemId, out var known) ? known : drops[itemId] = LoadDrop(itemId);

    private bool LoadDrop(uint itemId)
    {
        if (!data.GetExcelSheet<Item>().TryGetRow(itemId, out var row) || row.Rarity != 1)
            return false;

        var category = data.GetExcelSheet<ItemUICategory>(ClientLanguage.English)
            .TryGetRow(row.ItemUICategory.RowId, out var c) ? c.Name.ExtractText() : string.Empty;
        if (!LootCategories.Contains(category))
            return false;

        gathered ??= data.GetExcelSheet<GatheringItem>().Select(g => g.Item.RowId).ToHashSet();
        crafted ??= data.GetExcelSheet<Recipe>().Select(r => r.ItemResult.RowId).ToHashSet();
        return !gathered.Contains(itemId) && !crafted.Contains(itemId);
    }

    private readonly Dictionary<uint, ItemRules> rules = [];

    public ItemRules Rules(uint itemId) =>
        rules.TryGetValue(itemId, out var known) ? known : rules[itemId] = LoadRules(itemId);

    private ItemRules LoadRules(uint itemId)
    {
        if (!data.GetExcelSheet<Item>().TryGetRow(itemId, out var row))
            return new ItemRules(false, false, false, false);

        // Expert delivery takes green or better equipment whose item level pays seals.
        var seals = row.EquipSlotCategory.RowId != 0 && row.Rarity >= 2
                    && data.GetExcelSheet<GCSupplyDutyReward>().TryGetRow(row.LevelItem.RowId, out var reward)
                    && reward.SealsExpertDelivery > 0;
        return new ItemRules(row.PriceLow > 0, seals, !row.IsIndisposable, row.MaterializeType > 0);
    }

    /// <summary>Name as the game client itself writes it, to check what a game dialog is about.</summary>
    public string ClientName(uint itemId) =>
        data.GetExcelSheet<Item>().TryGetRow(itemId, out var row) ? row.Name.ExtractText() : string.Empty;

    private Dictionary<uint, FurnishingKind> LoadFurnishings()
    {
        var result = new Dictionary<uint, FurnishingKind>();
        foreach (var row in data.GetExcelSheet<Lumina.Excel.Sheets.HousingFurniture>())
            result[row.Item.RowId] = FurnishingKind.Indoor;
        foreach (var row in data.GetExcelSheet<HousingYardObject>())
            result[row.Item.RowId] = FurnishingKind.Outdoor;
        result.Remove(0);
        return result;
    }

    private static int? ArmouryContainer(Item item)
    {
        if (item.EquipSlotCategory.RowId == 0 || item.EquipSlotCategory.ValueNullable is not { } slot)
            return null;

        InventoryType? type =
            slot.MainHand == 1 ? InventoryType.ArmoryMainHand
            : slot.OffHand == 1 ? InventoryType.ArmoryOffHand
            : slot.Head == 1 ? InventoryType.ArmoryHead
            : slot.Body == 1 ? InventoryType.ArmoryBody
            : slot.Gloves == 1 ? InventoryType.ArmoryHands
            : slot.Waist == 1 ? InventoryType.ArmoryWaist
            : slot.Legs == 1 ? InventoryType.ArmoryLegs
            : slot.Feet == 1 ? InventoryType.ArmoryFeets
            : slot.Ears == 1 ? InventoryType.ArmoryEar
            : slot.Neck == 1 ? InventoryType.ArmoryNeck
            : slot.Wrists == 1 ? InventoryType.ArmoryWrist
            : slot.FingerL == 1 || slot.FingerR == 1 ? InventoryType.ArmoryRings
            : slot.SoulCrystal == 1 ? InventoryType.ArmorySoulCrystal
            : null;
        return (int?)type;
    }

    public void SetLanguage(ClientLanguage value)
    {
        if (language == value)
            return;

        language = value;
        cache.Clear();
    }

    public ItemInfo Get(uint itemId)
    {
        if (cache.TryGetValue(itemId, out var info))
            return info;

        if (data.GetExcelSheet<Item>(language).TryGetRow(itemId, out var row))
        {
            var categoryId = row.ItemUICategory.RowId;
            var category = data.GetExcelSheet<ItemUICategory>(language).TryGetRow(categoryId, out var c)
                ? c.Name.ExtractText()
                : string.Empty;
            info = new ItemInfo(
                row.Name.ExtractText(), category, categoryId, row.Icon,
                (int)row.StackSize, (int)row.LevelItem.RowId);
        }
        else
        {
            info = new ItemInfo($"#{itemId}", string.Empty, 0, 0, 1, 0);
        }

        cache[itemId] = info;
        return info;
    }
}
