using System;
using System.Collections.Generic;

namespace EorzeanVault.Core;

public enum StorageSource
{
    Inventory,
    Armoury,
    Saddlebag,
    PremiumSaddlebag,
    RetainerInventory,
    RetainerEquipment, // no longer used; kept so saved data keeps its numbering
    Storeroom,
}

public sealed record ItemStack(uint ItemId, bool Hq, bool Collectable, int Quantity, int Slot);

/// <summary>Last known contents of one game container.</summary>
public sealed class ContainerSnapshot
{
    public StorageSource Source { get; set; }

    /// <summary>Retainer id or house id; 0 for the character's own storage.</summary>
    public ulong OwnerId { get; set; }

    public int Container { get; set; }
    public int Capacity { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public List<ItemStack> Items { get; set; } = [];
}

public sealed class CharacterVault
{
    public Dictionary<string, ContainerSnapshot> Containers { get; set; } = [];
    public Dictionary<ulong, string> RetainerNames { get; set; } = [];

    /// <summary>Item count the game reports for each retainer, known before its items are read.</summary>
    public Dictionary<ulong, int> RetainerItemCounts { get; set; } = [];

    public bool HasPremiumSaddlebag { get; set; }

    public static string Key(ulong ownerId, int container) => $"{ownerId}:{container}";
}
