using System;
using System.IO;
using System.Text.Json;

namespace EorzeanVault.Core;

/// <summary>One JSON file per character inside the plugin's config folder.</summary>
public sealed class VaultStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private string PathFor(ulong contentId) => Path.Combine(directory, $"vault-{contentId:X16}.json");

    public CharacterVault Load(ulong contentId)
    {
        var path = PathFor(contentId);
        if (!File.Exists(path))
            return new CharacterVault();

        try
        {
            return JsonSerializer.Deserialize<CharacterVault>(File.ReadAllText(path), Options) ?? new CharacterVault();
        }
        catch (JsonException)
        {
            // Keep the damaged file for inspection instead of overwriting it.
            File.Move(path, path + ".broken", true);
            return new CharacterVault();
        }
    }

    public void Save(ulong contentId, CharacterVault vault)
    {
        Directory.CreateDirectory(directory);
        var path = PathFor(contentId);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(vault, Options));
        File.Move(path + ".tmp", path, true);
    }
}
