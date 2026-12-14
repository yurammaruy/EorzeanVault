using Dalamud.Configuration;

namespace EorzeanVault;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>pt (default), en, ja, de or fr.</summary>
    public string Language { get; set; } = "pt";

    public bool CombineStacks { get; set; } = true;
    public bool GridView { get; set; } = true;
    public float IconSize { get; set; } = 44f;

    /// <summary>Experimental: not yet confirmed in game, so it starts off.</summary>
    public bool StoreroomMoves { get; set; }
}
