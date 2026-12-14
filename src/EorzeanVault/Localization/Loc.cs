using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace EorzeanVault.Localization;

public static class Loc
{
    public static readonly (string Code, string Name)[] Languages =
    [
        ("pt", "Português"), ("en", "English"), ("ja", "日本語"), ("de", "Deutsch"), ("fr", "Français"),
    ];

    private static Dictionary<string, string> current = [];
    private static Dictionary<string, string> fallback = [];

    public static CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

    public static void Load(string code)
    {
        fallback = Read("pt");
        current = Read(code);
        Culture = CultureInfo.GetCultureInfo(code == "pt" ? "pt-BR" : code);
    }

    public static string T(string key) =>
        current.TryGetValue(key, out var value) || fallback.TryGetValue(key, out value) ? value : key;

    public static string T(string key, params object[] args) => string.Format(Culture, T(key), args);

    private static Dictionary<string, string> Read(string code)
    {
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"EorzeanVault.Localization.{code}.json");
        if (stream == null)
            return [];

        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(reader.ReadToEnd()) ?? [];
    }
}
