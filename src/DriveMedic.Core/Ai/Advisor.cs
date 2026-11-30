using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Ai;

/// <summary>The AI's opinion. The model receives only metadata (name, extension, size, dates), never the content, and
/// never executes anything: its answer becomes a suggestion on screen.</summary>
public sealed partial class Advisor(OllamaClient client)
{
    private const int BatchSize = 15;
    private const int MaxItems = 120;

    private static string SystemPrompt() => $$"""
        You are a PC cleanup assistant talking to the user in {{L.CurrentEnglishName}}.
        You receive file metadata (never the content) and classify each file.

        For each file return:
        - "i": the index that came in the input
        - "v": "keep" (probably important, keep), "review" (doubtful, the human decides) or "discard" (safe to discard)
        - "c": a short category in {{L.CurrentEnglishName}}, at most 3 words
        - "r": ONE short sentence in {{L.CurrentEnglishName}} explaining why, addressed to the user

        Each entry has "days_unused" and "guess" (the automatic classification the program already computed).
        Use the guess as a starting point and only disagree when the file name points to something else.

        Judging rules:
        - "days_unused" is the most important factor. Under 30 days is recent; over 90 is abandoned. Cite the number in "r".
        - When in doubt, use "review". Never use "discard" when the file could be irreplaceable.
        - Personal documents, photos, your own videos, spreadsheets, keys, backups, certificates, wallets and work projects: always "keep".
        - Installers, updaters, redistributable packages and system disk images untouched for months: usually "discard".
        - Generic name (download, new, untitled, file): "review", because the name says nothing.
        - Large size alone does not justify discarding.
        - Write a different "r" for each file. Never repeat the same sentence.

        Answer only with the requested JSON.
        """;

    private static readonly JsonNode Schema = JsonNode.Parse("""
        {"type":"object","properties":{"files":{"type":"array","items":{"type":"object","properties":{
        "i":{"type":"integer"},"v":{"type":"string","enum":["keep","review","discard"]},
        "c":{"type":"string"},"r":{"type":"string"}},"required":["i","v","c","r"]}}},"required":["files"]}
        """)!;

    private static readonly HashSet<string> CommonWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "de", "do", "da", "que", "para", "com", "em", "os", "as", "espa\u00e7o", "arquivos", "voc\u00ea", "n\u00e3o", "mais", "o", "a", "e",
    };

    private static readonly HashSet<string> CommonEnglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "of", "to", "and", "is", "in", "for", "it", "that", "this", "you", "your", "with", "on", "are", "most", "can", "from",
    };

    public string Model => client.Model;

    /// <summary>Refines the group's items in batches. If the AI fails midway, the rest keeps the local rule.</summary>
    /// <param name="mayPreselect">False for groups where nothing should come pre-selected (e.g. huge files).</param>
    public async Task<int> ReviewGroupAsync(FindingGroup group, bool mayPreselect, IProgress<string>? progress, CancellationToken ct)
    {
        var targets = group.Findings.Take(MaxItems).ToList();
        var done = 0;
        for (var start = 0; start < targets.Count; start += BatchSize)
        {
            var batch = targets.Skip(start).Take(BatchSize).ToList();
            progress?.Report(L.F("AI is analyzing {0}-{1} of {2} ({3})...", start + 1, start + batch.Count, targets.Count, group.Title));
            try
            {
                await ReviewBatchAsync(group, batch, mayPreselect, ct).ConfigureAwait(false);
                done += batch.Count;
            }
            catch (OllamaException e)
            {
                group.Error = L.F("The AI stopped midway ({0}). The items already reviewed stand; the rest kept the automatic rule.", e.Message);
                break;
            }
        }
        return done;
    }

    private async Task ReviewBatchAsync(FindingGroup group, List<Finding> batch, bool mayPreselect, CancellationToken ct)
    {
        var input = new JsonArray(batch.Select((f, i) => (JsonNode)new JsonObject
        {
            ["i"] = i,
            ["name"] = f.DisplayName,
            ["extension"] = f.Extension,
            ["size"] = Bytes.Format(f.SizeBytes),
            ["days_unused"] = f.DaysUnused,
            ["folder"] = Path.GetFileName(Path.GetDirectoryName(f.Path) ?? ""),
            ["guess"] = f.Category,
            ["guess_verdict"] = f.Verdict switch { Verdict.Discard => "discard", Verdict.Keep => "keep", _ => "review" },
        }).ToArray());
        var user = $"Scan category: {group.Title}. {group.Description}\nFiles:\n{input.ToJsonString()}";
        var raw = await client.ChatAsync([("system", SystemPrompt()), ("user", user)], Schema, 0.1, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);

        JsonNode? doc;
        try
        {
            doc = JsonNode.Parse(raw);
        }
        catch (JsonException e)
        {
            throw new OllamaException(L.F("The model did not return valid JSON: {0}", raw[..Math.Min(120, raw.Length)]), e);
        }
        // "arquivos" is the old (Portuguese) key, accepted for robustness.
        foreach (var line in (doc?["files"] ?? doc?["arquivos"])?.AsArray() ?? [])
        {
            if (line?["i"] is not JsonValue iv || !iv.TryGetValue<int>(out var i) || i < 0 || i >= batch.Count)
            {
                continue;
            }
            var f = batch[i];
            f.Verdict = (line["v"]?.GetValue<string>()) switch
            {
                "discard" => Verdict.Discard,
                "keep" => Verdict.Keep,
                _ => Verdict.Review,
            };
            if (line["c"]?.GetValue<string>() is { Length: > 0 } c)
            {
                f.Category = c.Length > 40 ? c[..40] : c;
            }
            if (line["r"]?.GetValue<string>() is { Length: > 0 } r && LooksLikeCurrentLanguage(r))
            {
                f.Reason = r.Length > 300 ? r[..300] : r;
            }
            f.AiScored = true;
            // Only "discard" comes selected. Selecting executes nothing: it still goes through confirmation.
            f.IsSelected = mayPreselect && f.Verdict == Verdict.Discard;
        }
    }

    /// <summary>A short paragraph about the scan. If the AI fails or strays from the language, the program writes it itself.</summary>
    public async Task<string> SummarizeAsync(IReadOnlyList<FindingGroup> groups, CancellationToken ct)
    {
        var useful = groups.Where(g => g.Findings.Count > 0).ToList();
        if (useful.Count == 0)
        {
            return L.T("Nothing relevant found. Your PC is clean.");
        }
        // The numbers come from here, exact. A small model mixes up a category total with the overall total, so it only advises.
        var headline = Headline(useful);
        var data = new JsonArray(useful.Select(g => (JsonNode)new JsonObject
        {
            ["category"] = g.Title,
            ["items"] = g.Findings.Count,
            ["weight"] = g.TotalBytes >= useful.Max(x => x.TotalBytes) ? "the largest" : g.TotalBytes * 10 >= useful.Sum(x => x.TotalBytes) ? "large" : "small",
            ["already_selected"] = g.SelectedCount > 0,
            ["largest"] = new JsonArray(g.Findings.Take(4).Select(f => (JsonNode)JsonValue.Create(f.DisplayName)!).ToArray()),
        }).ToArray());
        var language = L.CurrentEnglishName;
        var instruction = $"You are a PC cleanup assistant. ALWAYS ANSWER IN {language.ToUpperInvariant()}, never in another language. "
            + "At most 2 sentences. Do NOT write numbers or sizes: the total already appears on screen. "
            + "Say what weighs the most and where to start. No lists, no markdown.";
        for (var attempt = 0; attempt < 2; attempt++)
        {
            string text;
            try
            {
                text = (await client.ChatAsync(
                    [("system", instruction), ("user", $"Advise, in {language}, about the result of this scan:\n" + data.ToJsonString())],
                    null, attempt == 0 ? 0.4 : 0.2, TimeSpan.FromSeconds(90), ct).ConfigureAwait(false)).Trim();
            }
            catch (OllamaException)
            {
                return LocalSummary(groups);
            }
            if (LooksLikeCurrentLanguage(text) && !CitesSizes(text))
            {
                return headline + " " + text;
            }
        }
        return LocalSummary(groups);
    }

    private static string Headline(IReadOnlyList<FindingGroup> useful)
    {
        var selected = useful.Sum(g => g.SelectedBytes);
        var total = useful.Sum(g => g.TotalBytes);
        return selected > 0
            ? L.F("You can safely free {0} right now (out of {1} found).", Bytes.Format(selected), Bytes.Format(total))
            : L.F("{0} found, but nothing was selected automatically.", Bytes.Format(total));
    }

    /// <summary>True if the text cites a size ("35.6 GB", "200 MB"): the model made up or swapped a number.</summary>
    internal static bool CitesSizes(string text) => SizeMention().IsMatch(text);

    [GeneratedRegex(@"\d\s*(B|KB|MB|GB|TB|bytes|gigas?|megas?|gigabytes?|megabytes?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SizeMention();

    /// <summary>Summary without a model: safety net and no-AI mode.</summary>
    public static string LocalSummary(IReadOnlyList<FindingGroup> groups)
    {
        var useful = groups.Where(g => g.Findings.Count > 0).ToList();
        if (useful.Count == 0)
        {
            return L.T("Nothing relevant found. Your PC is clean.");
        }
        var selected = useful.Sum(g => g.SelectedBytes);
        var total = useful.Sum(g => g.TotalBytes);
        var heaviest = useful.MaxBy(g => g.SelectedBytes > 0 ? g.SelectedBytes : g.TotalBytes)!;
        var text = selected > 0
            ? L.F("You can safely free {0} right now; it is already selected. ", Bytes.Format(selected))
            : L.T("Nothing was selected automatically. ");
        text += L.F("What weighs the most is “{0}”. ", heaviest.Title);
        if (total > selected)
        {
            text += L.F("Another {0} is left for you to decide item by item.", Bytes.Format(total - selected));
        }
        return text.Trim();
    }

    /// <summary>Checks that the model answered in the UI language (Portuguese or English), not in a stray one.</summary>
    internal static bool LooksLikeCurrentLanguage(string text) =>
        L.Current == L.Portuguese ? LooksPortuguese(text) : LooksEnglish(text);

    internal static bool LooksEnglish(string text) => LooksLike(text, CommonEnglishWords, CultureInfo.InvariantCulture);

    internal static bool LooksPortuguese(string text) => LooksLike(text, CommonWords, CultureInfo.GetCultureInfo("pt-BR"));

    private static bool LooksLike(string text, HashSet<string> commonWords, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        if (text.Any(c => c is >= '぀' and <= 'ヿ' or >= '一' and <= '鿿' or >= '가' and <= '힯'))
        {
            return false;
        }
        var words = text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('.', ',', ';', ':', '!', '?', '(', ')', '"', '“', '”', '\'').ToLower(culture))
            .ToHashSet();
        return words.Count(commonWords.Contains) >= (words.Count < 12 ? 2 : 3);
    }
}
