using System;
using System.Collections.Generic;
using System.Linq;

namespace EorzeanVault.Core;

public sealed record Location(StorageSource Source, ulong OwnerId, int Container, int Slot, int Quantity);

public sealed record VaultEntry(uint ItemId, bool Hq, bool Collectable, int Quantity, IReadOnlyList<Location> Locations);

/// <summary>Stacks of one item that could be merged to free slots.</summary>
public sealed record MergeSuggestion(VaultEntry Entry, int CurrentStacks, int NeededStacks)
{
    public int FreedSlots => CurrentStacks - NeededStacks;
}

public sealed record SourceSummary(StorageSource Source, ulong OwnerId, int Used, int Capacity, DateTime UpdatedUtc);

public static class VaultLogic
{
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
    public static List<VaultEntry> Build(CharacterVault vault, Func<ContainerSnapshot, bool> include, bool combine)
    {
        var slots = vault.Containers.Values
            .Where(include)
            .SelectMany(c => c.Items.Select(i =>
                (Item: i, Location: new Location(c.Source, c.OwnerId, c.Container, i.Slot, i.Quantity))));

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
