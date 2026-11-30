using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Overtune.Core.Localization;

// L is process-wide state; tests that switch language must not race the ones that read English text.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Overtune.Tests;

internal static class TestLanguage
{
    /// <summary>Every test starts in English, whatever the machine's display language or saved setting.</summary>
    [ModuleInitializer]
    internal static void UseEnglish() => L.Use(L.English);
}

/// <summary>Code and docs are English; every text the user sees goes through L and has a Portuguese entry.</summary>
public sealed partial class LocalizationTests
{
    private static readonly string Root = FindRoot();

    [Fact]
    public void Every_text_in_code_has_a_portuguese_translation()
    {
        var catalog = L.Catalog(L.Portuguese);
        var missing = UsedTexts().Where(t => !catalog.ContainsKey(t.Text)).Select(t => $"{t.Where}: \"{t.Text}\"").Distinct().ToList();
        Assert.True(missing.Count == 0, "Missing pt-BR entries:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void Every_translation_is_still_used()
    {
        var used = UsedTexts().Select(t => t.Text).ToHashSet(StringComparer.Ordinal);
        var unused = L.CatalogFiles().SelectMany(f => f.Entries.Keys.Where(k => !used.Contains(k)).Select(k => $"{f.Code}/{f.File}: \"{k}\"")).ToList();
        Assert.True(unused.Count == 0, "Unused catalog entries:\n" + string.Join("\n", unused));
    }

    [Fact]
    public void Translations_keep_the_same_placeholders()
    {
        var bad = L.CatalogFiles().SelectMany(f => f.Entries
                .Where(e => !Placeholders(e.Key).SetEquals(Placeholders(e.Value)))
                .Select(e => $"{f.Code}/{f.File}: \"{e.Key}\" -> \"{e.Value}\""))
            .ToList();
        Assert.True(bad.Count == 0, "Placeholder mismatch:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void Catalog_files_never_disagree()
    {
        var conflicts = L.CatalogFiles()
            .SelectMany(f => f.Entries.Select(e => (f.Code, e.Key, e.Value)))
            .GroupBy(e => (e.Code, e.Key))
            .Where(g => g.Select(e => e.Value).Distinct().Count() > 1)
            .Select(g => $"{g.Key.Code}: \"{g.Key.Key}\"")
            .ToList();
        Assert.True(conflicts.Count == 0, "Same text translated differently:\n" + string.Join("\n", conflicts));
    }

    [Fact]
    public void Texts_are_plain_literals_so_they_can_be_checked()
    {
        var bad = SourceFiles("*.cs")
            .Where(f => !InLocalizationFolder(f))
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (f, line, i)))
            .Where(x => NonLiteralCall().IsMatch(x.line))
            .Select(x => $"{Relative(x.f)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();
        Assert.True(bad.Count == 0, "L.T/L.F must receive a plain string literal:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void Xaml_texts_have_no_backslash_because_avalonia_drops_it()
    {
        var bad = SourceFiles("*.axaml")
            .SelectMany(f => XamlCall().Matches(File.ReadAllText(f)).Select(m => (f, m.Groups[1].Value)))
            .Where(x => x.Value.Contains('\\', StringComparison.Ordinal))
            .Select(x => $"{Relative(x.f)}: \"{x.Value}\"")
            .ToList();
        Assert.True(bad.Count == 0, "The markup parser treats \\ as an escape, so the lookup key changes:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void No_portuguese_left_in_code()
    {
        var hits = SourceFiles("*.cs", "*.axaml")
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "tests"), "*.cs", SearchOption.AllDirectories).Where(NotBuildOutput))
            .Where(f => !InLocalizationFolder(f))
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (f, line, i)))
            .Where(x => PortugueseLetters().IsMatch(x.line))
            .Select(x => $"{Relative(x.f)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();
        Assert.True(hits.Count == 0, "Portuguese text outside the catalogs:\n" + string.Join("\n", hits.Take(80)));
    }

    [Fact]
    public void Switching_language_translates_and_formats_numbers()
    {
        try
        {
            L.Use(L.Portuguese);
            Assert.Equal("Idioma", L.T("Language"));
            Assert.Equal("1.234", 1234.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));
            L.Use(L.English);
            Assert.Equal("Language", L.T("Language"));
            Assert.Equal("1,234", 1234.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));
        }
        finally
        {
            L.Use(L.English);
        }
    }

    [Fact]
    public void Unknown_language_falls_back_to_a_supported_one() =>
        Assert.Contains(L.Resolve("xx-YY"), L.Languages.Select(l => l.Code));

    private static IEnumerable<(string Where, string Text)> UsedTexts()
    {
        foreach (var file in SourceFiles("*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in CodeCall().Matches(text))
            {
                yield return (Relative(file), Regex.Unescape(m.Groups[1].Value));
            }
        }
        foreach (var file in SourceFiles("*.axaml"))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in XamlCall().Matches(text))
            {
                yield return (Relative(file), WebUtility.HtmlDecode(m.Groups[1].Value));
            }
        }
    }

    private static HashSet<string> Placeholders(string s) =>
        [.. PlaceholderRegex().Matches(s).Select(m => m.Groups[1].Value)];

    private static IEnumerable<string> SourceFiles(params string[] patterns) =>
        patterns.SelectMany(p => Directory.EnumerateFiles(Path.Combine(Root, "src"), p, SearchOption.AllDirectories)).Where(NotBuildOutput);

    private static bool NotBuildOutput(string f) =>
        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    private static string Relative(string f) => Path.GetRelativePath(Root, f);

    /// <summary>The lookup itself and the catalogs: the only places allowed to pass non-literals or hold Portuguese.</summary>
    private static bool InLocalizationFolder(string f) =>
        f.Contains($"{Path.DirectorySeparatorChar}Localization{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Overtune.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Overtune.slnx not found above the test output.");
    }

    [GeneratedRegex("""\bL\.[TF]\(\s*"((?:[^"\\]|\\.)*)"(?=\s*[,)])""")]
    private static partial Regex CodeCall();

    [GeneratedRegex("""\bL\.[TF]\((?!\s*"(?:[^"\\]|\\.)*"\s*[,)])""")]
    private static partial Regex NonLiteralCall();

    [GeneratedRegex(@"\{l:T '([^']*)'\}")]
    private static partial Regex XamlCall();

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex PlaceholderRegex();

    /// <summary>Accented letters that only show up in Portuguese text (tilde, cedilla, acute, circumflex, grave; both cases).</summary>
    [GeneratedRegex("[\u00E3\u00F5\u00E7\u00E1\u00E9\u00ED\u00F3\u00FA\u00E2\u00EA\u00F4\u00E0\u00C3\u00D5\u00C7\u00C1\u00C9\u00CD\u00D3\u00DA\u00C2\u00CA\u00D4\u00C0]")]
    private static partial Regex PortugueseLetters();
}

/// <summary>The screenshots in the docs come from the sample data, so in Portuguese it must read in Portuguese.</summary>
public sealed class DemoDataLanguageTests
{
    private static List<string> Texts()
    {
        var scan = DemoData.Scan();
        return [scan.Summary ?? "", .. scan.Groups.SelectMany(g => new[] { g.Title, g.Description, g.Note ?? "" }
            .Concat(g.Findings.Select(f => f.Reason)).Concat(g.Findings.Select(f => f.Label ?? "")))];
    }

    [Fact]
    public void The_sample_scan_reads_in_the_interface_language()
    {
        var english = Texts();
        List<string> portuguese;
        L.Use(L.Portuguese);
        try
        {
            portuguese = Texts();
        }
        finally
        {
            L.Use(L.English);
        }

        var same = english.Zip(portuguese).Where(p => p.First.Length > 0 && p.First == p.Second && p.First.Contains(' ')).Select(p => p.First).ToList();
        Assert.True(same.Count == 0, "Still in English:\n" + string.Join("\n", same));
    }
}

