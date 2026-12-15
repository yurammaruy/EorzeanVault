using System;
using System.Collections.Generic;
using System.Linq;

namespace EorzeanVault.Core;

[Flags]
public enum ItemMark
{
    None = 0,
    Sell = 1,
    Seals = 2,
    Trash = 4,
    Extract = 8,
}

/// <summary>One live slot an action should be applied to.</summary>
public sealed record Target(StorageSource Source, int Container, int Slot, uint ItemId, bool Hq);

public static class Marks
{
    /// <summary>The ways an item can leave the inventory; only one of them can be marked.</summary>
    private const ItemMark Disposal = ItemMark.Sell | ItemMark.Seals | ItemMark.Trash;

    /// <summary>Marks follow the item and its quality, not the slot, so they survive moving it.</summary>
    public static string Key(uint itemId, bool hq) => hq ? $"{itemId}:hq" : $"{itemId}";

    public static ItemMark Of(CharacterVault vault, uint itemId, bool hq) =>
        vault.Marks.GetValueOrDefault(Key(itemId, hq));

    public static ItemMark Toggle(ItemMark current, ItemMark mark)
    {
        if ((current & mark) != 0)
            return current & ~mark;

        return (mark & Disposal) != 0 ? (current & ~Disposal) | mark : current | mark;
    }

    public static void Toggle(CharacterVault vault, uint itemId, bool hq, ItemMark mark)
    {
        var next = Toggle(Of(vault, itemId, hq), mark);
        if (next == ItemMark.None)
            vault.Marks.Remove(Key(itemId, hq));
        else
            vault.Marks[Key(itemId, hq)] = next;
    }

    public static void Add(CharacterVault vault, uint itemId, bool hq, ItemMark mark)
    {
        var current = Of(vault, itemId, hq);
        if ((current & mark) == 0)
            vault.Marks[Key(itemId, hq)] = (mark & Disposal) != 0 ? (current & ~Disposal) | mark : current | mark;
    }

    /// <summary>Stacks carrying a mark, ready or not.</summary>
    public static int Count(CharacterVault vault, ItemMark mark) =>
        vault.Containers.Values
            .Where(c => Reaches(c.Source, mark))
            .Sum(c => c.Items.Count(i => (Of(vault, i.ItemId, i.Hq) & mark) != 0));

    /// <summary>Marks every item that can be extracted right now.</summary>
    public static int MarkReady(CharacterVault vault, Func<uint, bool> extractable)
    {
        var count = 0;
        foreach (var item in vault.Containers.Values.Where(c => Reaches(c.Source, ItemMark.Extract)).SelectMany(c => c.Items))
        {
            if (item.Spiritbond < 10000 || item.Collectable || !extractable(item.ItemId)
                || (Of(vault, item.ItemId, item.Hq) & ItemMark.Extract) != 0)
                continue;

            Add(vault, item.ItemId, item.Hq, ItemMark.Extract);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Marks as trash, once per item, what <paramref name="isDrop"/> says is common loot. Because
    /// each item is only auto-marked once, taking the mark off keeps it off.
    /// </summary>
    public static bool AutoTrash(CharacterVault vault, Func<uint, bool> isDrop)
    {
        var changed = false;
        foreach (var item in vault.Containers.Values.Where(c => Reaches(c.Source, ItemMark.Trash)).SelectMany(c => c.Items))
        {
            var key = Key(item.ItemId, item.Hq);
            if (vault.AutoMarked.Contains(key) || !isDrop(item.ItemId))
                continue;

            vault.AutoMarked.Add(key);
            changed = true;
            if ((Of(vault, item.ItemId, item.Hq) & Disposal) == 0)
                Add(vault, item.ItemId, item.Hq, ItemMark.Trash);
        }

        return changed;
    }

    /// <summary>Storage that can carry a mark: what the character has with them, never retainers.</summary>
    public static bool Actionable(StorageSource source) =>
        source is StorageSource.Inventory or StorageSource.Armoury
            or StorageSource.Saddlebag or StorageSource.PremiumSaddlebag;

    /// <summary>
    /// Shops and delivery only see bags and armoury. Trash and extraction also reach the saddlebags,
    /// whose items are first brought to the bags.
    /// </summary>
    public static bool Reaches(StorageSource source, ItemMark mark) =>
        source is StorageSource.Inventory or StorageSource.Armoury
        || (mark is ItemMark.Trash or ItemMark.Extract
            && source is StorageSource.Saddlebag or StorageSource.PremiumSaddlebag);

    /// <summary>
    /// Slots carrying a mark. Gear set items are never offered for disposal, nor are items with
    /// materia attached; extraction only takes fully spiritbonded ones.
    /// </summary>
    public static List<Target> Targets(CharacterVault vault, ItemMark mark, Func<uint, bool> inGearSet) =>
        vault.Containers.Values
            .Where(c => Reaches(c.Source, mark))
            .OrderBy(c => c.Source).ThenBy(c => c.Container)
            .SelectMany(c => c.Items
                .Where(i => (Of(vault, i.ItemId, i.Hq) & mark) != 0 && Allowed(i, mark, inGearSet))
                .Select(i => new Target(c.Source, c.Container, i.Slot, i.ItemId, i.Hq)))
            .ToList();

    public static bool Allowed(ItemStack item, ItemMark mark, Func<uint, bool> inGearSet) =>
        mark == ItemMark.Extract
            ? item.Spiritbond >= 10000 && !item.Collectable
            : !item.Melded && !inGearSet(item.ItemId);
}
