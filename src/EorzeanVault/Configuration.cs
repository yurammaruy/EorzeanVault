using Dalamud.Configuration;

namespace EorzeanVault;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>pt (default), en, ja, de or fr.</summary>
    public string Language { get; set; } = "pt";

    public bool CombinePanelStacks { get; set; }
    /// <summary>Opens the game's saddlebag along with the vault, so it is read and can receive items.</summary>
    public bool OpenSaddlebag { get; set; } = true;
    /// <summary>Opening the game's inventory with its key (I) opens the vault instead.</summary>
    public bool ReplaceInventoryKey { get; set; }

    /// <summary>Marks plain monster-loot crafting materials as trash, once each.</summary>
    public bool AutoTrashMaterials { get; set; }

    /// <summary>Hides gear set items from the Armoury panel and counts them apart.</summary>
    public bool HideGearSetItems { get; set; }

    public float IconSize { get; set; } = 40f;

    /// <summary>Experimental: not yet confirmed in game, so it starts off.</summary>
    public bool StoreroomMoves { get; set; }
}
