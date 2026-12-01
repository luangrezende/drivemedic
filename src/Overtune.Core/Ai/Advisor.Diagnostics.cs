using System.Text.Json.Nodes;
using Overtune.Core.Diagnostics;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Core.Ai;

public sealed partial class Advisor
{
    /// <summary>Summary of the diagnostics by the local AI when it is on and ready, otherwise by the rules.
    /// Model is null when the rules wrote it. Never downloads anything.</summary>
    public static async Task<(string Text, string? Model)> SummarizeIssuesAsync(IReadOnlyList<DiagnosticIssue> issues, Settings settings,
        ICommandRunner runner, KnownFolders env, CancellationToken ct)
    {
        if (!settings.UseAi || issues.Count == 0)
        {
            return (LocalIssueSummary(issues), null);
        }
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var ollama = new OllamaClient(http, PortableAi.UrlFor(settings.OllamaUrl));
        try
        {
            var ready = await new OllamaSetup(ollama, http, runner, env, PortableAi.Current).EnsureReadyAsync(settings.Model, allowDownloads: false, null, ct).ConfigureAwait(false);
            if (ready.Ready)
            {
                var advisor = new Advisor(ollama);
                if (await advisor.TrySummarizeIssuesAsync(issues, ct).ConfigureAwait(false) is { } text)
                {
                    return (text, advisor.Model);
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException)
        {
            // The rules write it instead.
        }
        return (LocalIssueSummary(issues), null);
    }

    /// <summary>A short paragraph on the diagnostics: what is most serious and where to start. The AI sees only the
    /// issue titles and details. Null if it fails or answers in another language.</summary>
    public async Task<string?> TrySummarizeIssuesAsync(IReadOnlyList<DiagnosticIssue> issues, CancellationToken ct)
    {
        var data = new JsonArray(issues.Take(12).Select(i => (JsonNode)new JsonObject
        {
            ["severity"] = i.Severity.ToString().ToLowerInvariant(),
            ["issue"] = i.Title,
            ["detail"] = i.Detail,
        }).ToArray());
        var language = L.CurrentEnglishName;
        var instruction = $"You are an experienced PC repair technician. ALWAYS ANSWER IN {language.ToUpperInvariant()}, never in another language. "
            + "At most 3 short sentences, in plain words for someone who is not technical. Say which issue matters most, its most "
            + "likely cause and the first thing to do. If several issues share a cause, say so. Do not invent issues. No lists, no markdown.";
        for (var attempt = 0; attempt < 2; attempt++)
        {
            string text;
            try
            {
                text = (await client.ChatAsync(
                    [("system", instruction), ("user", $"Advise, in {language}, about what this PC recorded:\n" + data.ToJsonString())],
                    null, attempt == 0 ? 0.3 : 0.1, TimeSpan.FromSeconds(90), ct).ConfigureAwait(false)).Trim();
            }
            catch (OllamaException)
            {
                return null;
            }
            if (LooksLikeCurrentLanguage(text))
            {
                return text;
            }
        }
        return null;
    }

    /// <summary>Summary without a model: safety net and no-AI mode.</summary>
    public static string LocalIssueSummary(IReadOnlyList<DiagnosticIssue> issues)
    {
        if (issues.Count == 0)
        {
            return L.T("Windows did not record anything worrying.");
        }
        var first = issues.MaxBy(i => i.Severity)!;
        return first.Severity switch
        {
            IssueSeverity.Problem => L.F("Start with “{0}”, the most serious one.", first.Title),
            IssueSeverity.Attention => L.F("Start with “{0}”.", first.Title),
            _ => L.T("Below are a few tips to keep the PC running well."),
        };
    }
}
