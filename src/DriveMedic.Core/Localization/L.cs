using System.Globalization;
using System.Text.Json;

namespace DriveMedic.Core.Localization;

public sealed record LanguageOption(string Code, string NativeName, string EnglishName);

/// <summary>
/// UI text lookup. English is the source language: the English sentence itself is the key, so code reads naturally
/// and a missing translation falls back to English instead of showing a key.
/// Translations live in <c>Localization/&lt;code&gt;/*.json</c> (flat objects: "English text": "translated text"),
/// embedded in this assembly. Every literal passed to <see cref="T"/>/<see cref="F"/> must be a plain string literal
/// so the localization tests can find it and check that each language has it.
/// </summary>
public static class L
{
    public const string English = "en";
    public const string Portuguese = "pt-BR";

    private const string ResourcePrefix = "i18n/";

    public static IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new(English, "English", "English"),
        new(Portuguese, "Português (Brasil)", "Brazilian Portuguese"),
    ];

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Catalogs = new(LoadCatalogs);

    public static string Current { get; private set; } = English;

    /// <summary>Name of the current language in English, for prompts sent to the local AI.</summary>
    public static string CurrentEnglishName => Languages.First(l => l.Code == Current).EnglishName;

    /// <summary>Windows display language: Portuguese if it is any Portuguese, English otherwise.</summary>
    public static string SystemDefault() =>
        CultureInfo.InstalledUICulture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase) ? Portuguese : English;

    /// <summary>A supported code (case-insensitive), or the system default when null/unknown.</summary>
    public static string Resolve(string? code) =>
        Languages.FirstOrDefault(l => l.Code.Equals(code?.Trim(), StringComparison.OrdinalIgnoreCase))?.Code ?? SystemDefault();

    /// <summary>Switches the text language and the number/date format of the whole process.</summary>
    public static void Use(string? code)
    {
        Current = Resolve(code);
        var culture = CultureInfo.GetCultureInfo(Current == English ? "en-US" : Current);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public static string T(string text) =>
        Current != English && Catalog(Current).TryGetValue(text, out var translated) ? translated : text;

    /// <summary>Composite format ("{0} free of {1}") translated first, then formatted with the current culture.</summary>
    public static string F(string format, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(format), args);

    public static IReadOnlyDictionary<string, string> Catalog(string code) =>
        Catalogs.Value.TryGetValue(code, out var c) ? c : new Dictionary<string, string>();

    /// <summary>Every catalog file per language, for the tests that check coverage and conflicts.</summary>
    public static IReadOnlyList<(string Code, string File, IReadOnlyDictionary<string, string> Entries)> CatalogFiles()
    {
        var files = new List<(string, string, IReadOnlyDictionary<string, string>)>();
        var assembly = typeof(L).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order())
        {
            var parts = name[ResourcePrefix.Length..].Split('/', '\\');
            if (parts.Length != 2)
            {
                continue;
            }
            using var stream = assembly.GetManifestResourceStream(name)!;
            var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
            files.Add((parts[0], parts[1], entries));
        }
        return files;
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadCatalogs()
    {
        var merged = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, _, entries) in CatalogFiles())
        {
            var target = merged.TryGetValue(code, out var t) ? t : merged[code] = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in entries)
            {
                target.TryAdd(key, value);
            }
        }
        return merged.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, string>)p.Value, StringComparer.OrdinalIgnoreCase);
    }
}
