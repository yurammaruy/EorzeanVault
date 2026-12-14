using System.Collections.Generic;
using System.Linq;

namespace EorzeanVault.Core;

public enum FurnishingKind { None, Indoor, Outdoor }

/// <summary>What decides where an item may go.</summary>
/// <param name="ArmouryContainer">Armoury Chest container for this gear, or null if it is not gear.</param>
public sealed record ItemTraits(int StackSize, int? ArmouryContainer, FurnishingKind Furnishing);

public sealed record SlotState(int Container, int Slot, uint ItemId, bool Hq, bool Collectable, int Quantity)
{
    public bool Empty => ItemId == 0;
}

public static class MoveRules
{
    /// <summary>Destinations the game could accept for an item kept in <paramref name="from"/>.</summary>
    public static List<StorageSource> Targets(StorageSource from, ItemTraits item, bool storeroomEnabled)
    {
        var targets = new List<StorageSource>();
        switch (from)
        {
            case StorageSource.Inventory:
                targets.AddRange([
                    StorageSource.Armoury, StorageSource.Saddlebag, StorageSource.PremiumSaddlebag,
                    StorageSource.RetainerInventory, StorageSource.Storeroom,
                ]);
                break;
            case StorageSource.Armoury:
                targets.AddRange([
                    StorageSource.Inventory, StorageSource.Saddlebag, StorageSource.PremiumSaddlebag,
                    StorageSource.RetainerInventory,
                ]);
                break;
            case StorageSource.Saddlebag:
            case StorageSource.PremiumSaddlebag:
                targets.AddRange([StorageSource.Inventory, StorageSource.Armoury]);
                break;
            case StorageSource.RetainerInventory:
            case StorageSource.Storeroom:
                targets.Add(StorageSource.Inventory);
                break;
        }

        if (item.ArmouryContainer == null)
            targets.Remove(StorageSource.Armoury);

        // The storeroom is only for decorations.
        if (item.Furnishing == FurnishingKind.None || !storeroomEnabled)
            targets.Remove(StorageSource.Storeroom);
        if (from == StorageSource.Storeroom && !storeroomEnabled)
            targets.Clear();

        return targets;
    }

    /// <summary>A partial stack of the same item first, otherwise the first empty slot.</summary>
    public static SlotState? PickSlot(IReadOnlyList<SlotState> destination, SlotState item, int stackSize) =>
        destination.FirstOrDefault(s =>
            !item.Collectable && !s.Collectable && s.ItemId == item.ItemId && s.Hq == item.Hq && s.Quantity < stackSize)
        ?? destination.FirstOrDefault(s => s.Empty);

    /// <summary>The move happened if the source slot no longer holds what it did.</summary>
    public static bool HasLeft(SlotState before, SlotState now) =>
        now.ItemId != before.ItemId || now.Hq != before.Hq || now.Quantity < before.Quantity;
}
