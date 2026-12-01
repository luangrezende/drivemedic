using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Overtune.Core.Ai;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Core;

public sealed class ScanResult
{
    public List<FindingGroup> Groups { get; } = [];

    public string Summary { get; set; } = "";

    /// <summary>Model used, or null if the AI was off or unavailable.</summary>
    public string? AiModel { get; set; }

    public string? AiProblem { get; set; }

    public TimeSpan Duration { get; set; }

    public IEnumerable<Finding> Selected => Groups.SelectMany(g => g.Findings).Where(f => f.IsSelected);

    public long SelectedBytes => Groups.Sum(g => g.SelectedBytes);

    public long TotalBytes => Groups.Sum(g => g.TotalBytes);
}

/// <summary>Runs the scanners (in parallel, up to 3 at a time) and calls the AI only on groups where the rules are not conclusive.</summary>
public sealed class ScanEngine(ScanContext ctx, HttpClient? http = null)
{
    public static IReadOnlyList<IScanner> AllScanners { get; } =
    [
        new TempScanner(),
        new AppCachesScanner(),
        new SystemActionsScanner(),
        new InstallersScanner(),
        new DuplicatesScanner(),
        new BigFilesScanner(),
        new DownloadsScanner(),
        new DevCachesScanner(),
        new ProjectsScanner(),
    ];

    /// <summary>What is on by default: everything except organizing Downloads (it frees no space).</summary>
    public static IReadOnlySet<string> DefaultEnabled { get; } = AllScanners.Select(s => s.Id).Where(id => id != "downloads").ToHashSet();

    public async Task<ScanResult> RunAsync(IEnumerable<string> enabled, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        var ids = enabled.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scanners = AllScanners.Where(s => ids.Contains(s.Id)).ToList();
        var result = new ScanResult();
        if (scanners.Count == 0)
        {
            return result;
        }

        var fractions = new double[scanners.Count];
        var gate = new Lock();
        void Report(int index, ScanProgress p)
        {
            lock (gate)
            {
                fractions[index] = p.Fraction;
                progress?.Report(new ScanProgress(p.Message, fractions.Average() * 0.85));
            }
        }

        using var throttle = new SemaphoreSlim(3);
        var tasks = scanners.Select(async (scanner, index) =>
        {
            await throttle.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await scanner.ScanAsync(ctx, new SyncProgress<ScanProgress>(p => Report(index, p)), ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return new FindingGroup(scanner.Id, scanner.Title, scanner.Description) { Error = L.F("Failed: {0}", e.Message) };
            }
            finally
            {
                Report(index, new ScanProgress(L.F("{0}: done", scanner.Title), 1));
                throttle.Release();
            }
        }).ToList();
        var groups = await Task.WhenAll(tasks).ConfigureAwait(false);
        result.Groups.AddRange(groups.Where((g, i) => g.Findings.Count > 0 || g.Error is not null || !scanners[i].HiddenWhenEmpty));

        if (ctx.Settings.UseAi)
        {
            await ApplyAiAsync(result, scanners, progress, ct).ConfigureAwait(false);
        }
        else
        {
            result.Summary = Advisor.LocalSummary(result.Groups);
        }
        result.Duration = watch.Elapsed;
        progress?.Report(new ScanProgress(L.T("Done"), 1));
        return result;
    }

    private async Task ApplyAiAsync(ScanResult result, List<IScanner> scanners, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var ownClient = http is null;
        var client = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            var ollama = new OllamaClient(client, PortableAi.UrlFor(ctx.Settings.OllamaUrl));
            progress?.Report(new ScanProgress(L.T("Looking for the local AI (Ollama)..."), 0.86));
            // A scan only starts what already exists; installing and downloading a model is up to the full OllamaSetup (app or CLI).
            var ready = await new OllamaSetup(ollama, client, ctx.Runner, ctx.Env, PortableAi.Current)
                .EnsureReadyAsync(ctx.Settings.Model, allowDownloads: false, null, ct).ConfigureAwait(false);
            if (!ready.Ready)
            {
                result.AiProblem = L.F("{0} This time the suggestions come from the rules only.", ready.Message);
                result.Summary = Advisor.LocalSummary(result.Groups);
                return;
            }
            var advisor = new Advisor(ollama);
            result.AiModel = advisor.Model;
            var aiGroups = result.Groups.Where(g => g.Findings.Count > 0 && scanners.First(s => s.Id == g.ScannerId).UseAi).ToList();
            foreach (var group in aiGroups)
            {
                await advisor.ReviewGroupAsync(group, mayPreselect: group.ScannerId != "big-files",
                    new SyncProgress<string>(m => progress?.Report(new ScanProgress(m, 0.9))), ct).ConfigureAwait(false);
            }
            progress?.Report(new ScanProgress(L.T("AI is writing the summary..."), 0.97));
            result.Summary = await advisor.SummarizeAsync(result.Groups, ct).ConfigureAwait(false);
        }
        finally
        {
            if (ownClient)
            {
                client.Dispose();
            }
        }
    }
}

/// <summary>IProgress that calls back immediately (the default Progress&lt;T&gt; posts to the synchronization context and scrambles the order).</summary>
public sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

/// <summary>Plan file: the scan result saved to review and apply later (CLI).</summary>
public sealed class PlanFile
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        IgnoreReadOnlyProperties = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public DateTime Created { get; init; } = DateTime.Now;

    public string Summary { get; init; } = "";

    public List<PlanGroup> Groups { get; init; } = [];

    public static PlanFile From(ScanResult result) => new()
    {
        Summary = result.Summary,
        Groups = result.Groups.Select(g => new PlanGroup(g.ScannerId, g.Title, g.Findings, g.Note, g.Error)).ToList(),
    };

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }

    public static PlanFile Load(string path) =>
        JsonSerializer.Deserialize<PlanFile>(File.ReadAllText(path), Json) ?? throw new InvalidDataException(L.T("The plan file is empty."));
}

public sealed record PlanGroup(string ScannerId, string Title, List<Finding> Findings, string? Note, string? Error);
