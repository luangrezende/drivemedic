using System.Text;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

Console.OutputEncoding = Encoding.UTF8;
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "help";
var options = Options.Parse(args.Skip(1).ToArray());
var app = AppPaths.Default;
Directory.CreateDirectory(app.Root);
var settings = Settings.Load(app);
L.Use(options.Get("lang") ?? settings.Language);
var defaultPlan = Path.Combine(app.Root, "plan.json");

try
{
    return command switch
    {
        "scan" => await ScanAsync(cts.Token),
        "apply" => await ApplyAsync(cts.Token),
        "history" => History(),
        "undo" => Undo(),
        "ai" => await PrepareAiAsync(cts.Token),
        "diagnose" => await DiagnoseCommand.RunAsync(options, settings, cts.Token),
        "tweaks" => await TweaksCommand.RunAsync(options, app, cts.Token),
        "apps" => await AppsCommand.RunAsync(options, app, cts.Token),
        "updates" => await UpdatesCommand.RunAsync(options, cts.Token),
        "monitor" => await MonitorCommand.RunAsync(options, app, cts.Token),
        "health" => await DiskCommands.HealthAsync(options, cts.Token),
        "optimize" => await DiskCommands.OptimizeAsync(options, cts.Token),
        "speed" => await DiskCommands.SpeedAsync(options, cts.Token),
        "space" => await DiskCommands.SpaceAsync(args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)), cts.Token),
        _ => Help(),
    };
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine(L.T("Cancelled."));
    return 130;
}

// Installs Ollama, starts it and downloads a model if anything is missing. Failing here does not stop the scan.
async Task<int> PrepareAiAsync(CancellationToken ct)
{
    using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    var runner = new CommandRunner();
    var setup = new OllamaSetup(new OllamaClient(http, PortableAi.UrlFor(settings.OllamaUrl)), http, runner, KnownFolders.Real, PortableAi.Current);
    var last = "";
    var result = await setup.EnsureReadyAsync(settings.Model, allowDownloads: true, new SyncProgress<AiSetupProgress>(p =>
    {
        // Download: print every 10% so the terminal is not flooded.
        var line = p.Fraction is { } f && p.Stage != AiSetupStage.Ready ? $"{p.Message.Split("...")[0]}... {Math.Floor(f * 10) * 10:N0}%" : p.Message;
        if (line != last)
        {
            last = line;
            Console.Error.WriteLine("  " + line);
        }
    }), ct);
    return result.Ready ? 0 : 1;
}

async Task<int> ScanAsync(CancellationToken ct)
{
    if (options.Has("no-ai"))
    {
        settings.UseAi = false;
    }
    var ids = options.Get("only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        ?? [.. ScanEngine.DefaultEnabled];
    if (settings.UseAi)
    {
        await PrepareAiAsync(ct);
    }
    var ctx = new ScanContext(settings, KnownFolders.Real, app);
    Console.WriteLine(L.F("Overtune · scanning {0}{1}", string.Join(", ", ids), ctx.IsAdmin ? L.T(" · administrator") : ""));
    var last = "";
    var progress = new SyncProgress<ScanProgress>(p =>
    {
        if (p.Message != last)
        {
            last = p.Message;
            Console.Error.WriteLine($"  [{p.Fraction,4:P0}] {p.Message}");
        }
    });
    var result = await new ScanEngine(ctx).RunAsync(ids, progress, ct);

    Console.WriteLine();
    foreach (var g in result.Groups)
    {
        Console.WriteLine(L.F("■ {0}  —  {1} found, {2} selected", g.Title, Bytes.Format(g.TotalBytes), Bytes.Format(g.SelectedBytes)));
        if (g.Error is not null)
        {
            Console.WriteLine($"   ! {g.Error}");
        }
        if (g.Note is not null)
        {
            Console.WriteLine($"   · {g.Note}");
        }
        foreach (var f in g.Findings.Take(options.Has("all") ? int.MaxValue : 12))
        {
            var mark = f.IsSelected ? "[x]" : "[ ]";
            var admin = f.NeedsAdmin && !ctx.IsAdmin ? L.T(" (admin)") : "";
            Console.WriteLine($"   {mark} {f.SizeText,11}  {f.VerdictText,-10} {Trim(f.DisplayName, 46),-46}{admin}");
            if (options.Has("details"))
            {
                Console.WriteLine($"                         {f.Reason}");
            }
        }
        if (g.Findings.Count > 12 && !options.Has("all"))
        {
            Console.WriteLine("   " + L.F("... and {0} more (use --all)", g.Findings.Count - 12));
        }
        Console.WriteLine();
    }
    Console.WriteLine(L.F("Total found: {0} · selected for cleanup: {1}", Bytes.Format(result.TotalBytes), Bytes.Format(result.SelectedBytes)));
    Console.WriteLine(L.F("AI: {0} · {1:N0}s", result.AiModel ?? result.AiProblem ?? L.T("off"), result.Duration.TotalSeconds));
    Console.WriteLine();
    Console.WriteLine(result.Summary);

    var planPath = options.Get("plan") ?? defaultPlan;
    PlanFile.From(result).Save(planPath);
    Console.WriteLine();
    Console.WriteLine(L.F("Plan saved to {0}", planPath));
    Console.WriteLine(L.T("To see what would happen: otune apply --dry-run   ·   to clean: otune apply"));
    return 0;
}

async Task<int> ApplyAsync(CancellationToken ct)
{
    var planPath = options.Get("plan") ?? defaultPlan;
    if (!File.Exists(planPath))
    {
        Console.Error.WriteLine(L.F("Plan not found: {0}. Run 'otune scan' first.", planPath));
        return 2;
    }
    var plan = PlanFile.Load(planPath);
    var mode = options.Get("mode") switch
    {
        "recycle" => RemovalMode.RecycleBin,
        "quarantine" => RemovalMode.Quarantine,
        "delete" => RemovalMode.Delete,
        null => settings.Mode,
        var other => throw new ArgumentException(L.F("unknown mode: {0} (use delete, recycle or quarantine)", other)),
    };
    var onlyGroups = options.Get("only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
    var ctx = new ScanContext(settings, KnownFolders.Real, app);

    // Revalidate everything: the plan is a file and may have been edited or gone stale.
    var chosen = new List<Finding>();
    foreach (var g in plan.Groups.Where(g => onlyGroups is null || onlyGroups.Contains(g.ScannerId)))
    {
        foreach (var f in g.Findings.Where(f => f.IsSelected))
        {
            if (f.Action != ActionKind.Special)
            {
                var paths = f.Targets.Count > 0 ? f.Targets : [f.Path];
                string? Why(string p) => f.Action == ActionKind.CleanContents ? ctx.Safety.ReasonUnsafeToEmpty(p) : ctx.Safety.ReasonUnsafe(p);
                if (paths.FirstOrDefault(p => Why(p) is not null) is { } bad)
                {
                    Console.WriteLine(L.F("  blocked: {0} ({1})", bad, Why(bad)));
                    continue;
                }
                if (!paths.Any(p => File.Exists(p) || Directory.Exists(p)))
                {
                    continue;
                }
            }
            chosen.Add(f);
        }
    }
    var regenerable = chosen.Where(f => f.Regenerable || f.Action == ActionKind.Special).Sum(f => f.SizeBytes);
    var personal = chosen.Where(f => !f.Regenerable && f.Action == ActionKind.Discard).Sum(f => f.SizeBytes);
    Console.WriteLine(L.F("{0} items · cache and regenerable (deleted directly): {1} · personal files ({2}): {3}", chosen.Count, Bytes.Format(regenerable), ModeText(mode), Bytes.Format(personal)));

    if (options.Has("dry-run"))
    {
        foreach (var f in Executor.Order(chosen))
        {
            Console.WriteLine($"  {f.SizeText,11}  {f.Action,-14} {f.DisplayName}");
        }
        Console.WriteLine(L.T("Dry run: nothing was touched."));
        return 0;
    }

    var progress = new SyncProgress<ScanProgress>(p => Console.Error.WriteLine($"  [{p.Fraction,4:P0}] {p.Message}"));
    var report = await new Executor(ctx).RunAsync(chosen, mode, progress, ct);
    foreach (var item in report.Items)
    {
        Console.WriteLine($"  {(item.Ok ? L.T("ok") : L.T("ERROR")),-5} {Bytes.Format(item.FreedBytes),11}  {Trim(item.Finding.DisplayName, 40),-40} {item.Message}");
    }
    Console.WriteLine();
    Console.WriteLine(L.F("Deleted: {0} · free space on {1} rose by {2} (now {3} free)", Bytes.Format(report.FreedBytes), ctx.Env.SystemDrive, Bytes.Format(report.FreeGained), Bytes.Format(report.FreeAfter)));
    if (report.ParkedBytes > 0)
    {
        Console.WriteLine(L.F("In the Recycle Bin/quarantine: {0} (still using disk space until emptied)", Bytes.Format(report.ParkedBytes)));
    }
    if (report.Failed > 0)
    {
        Console.WriteLine(L.F("{0} items failed (see above).", report.Failed));
    }
    return report.Failed > 0 ? 1 : 0;
}

int History()
{
    var entries = new Journal(app).ReadAll();
    foreach (var e in entries.TakeLast(options.Has("all") ? int.MaxValue : 40))
    {
        var state = e.Undone ? L.T(" (undone)") : e.CanUndo ? " ↶" : "";
        Console.WriteLine($"{e.Id}  {e.When:g}  {e.ActionText,-12} {Bytes.Format(e.Size),10}  {e.Source}{state}");
    }
    Console.WriteLine(L.F("{0} records. ↶ = can be undone with: otune undo <id>", entries.Count));
    return 0;
}

int Undo()
{
    var ids = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
    if (ids.Count == 0)
    {
        Console.Error.WriteLine(L.T("Provide the ids (see 'otune history')."));
        return 2;
    }
    var (restored, warnings) = new Journal(app).Undo(ids);
    Console.WriteLine(L.F("{0} items restored.", restored));
    warnings.ForEach(w => Console.WriteLine("  " + w));
    return warnings.Count > 0 ? 1 : 0;
}

int Help()
{
    Console.WriteLine(L.T("Overtune (command line)"));
    Console.WriteLine();
    Console.WriteLine(L.T("  otune ai                    installs and prepares the local AI (scan also does this on its own)"));
    Console.WriteLine(L.T("  otune scan [--no-ai] [--only temp,apps,dev,...] [--details] [--all] [--plan file.json]"));
    Console.WriteLine(L.T("      Scans and saves a plan. Does not delete anything."));
    Console.WriteLine(L.T("  otune apply [--dry-run] [--mode delete|recycle|quarantine] [--only group,...] [--plan file.json]"));
    Console.WriteLine(L.T("      Runs the items selected in the plan. --dry-run only shows them."));
    Console.WriteLine(L.T("  otune history [--all]"));
    Console.WriteLine(L.T("  otune undo <id> [<id>...]"));
    Console.WriteLine();
    Console.WriteLine(L.T("  otune diagnose [--days 30] [--no-ai]"));
    Console.WriteLine(L.T("      errors, crashes and anomalies Windows recorded, with what to do about each one"));
    Console.WriteLine(L.T("  otune tweaks [--on ids | --off ids | --preset recommended|gaming|privacy | --undo-all]"));
    Console.WriteLine(L.T("      Windows settings for games, speed and privacy; without options, lists them"));
    Console.WriteLine(L.T("  otune apps [--remove ids | --suggested]"));
    Console.WriteLine(L.T("      preinstalled apps you may not need; without options, lists the ones on this PC"));
    Console.WriteLine(L.T("  otune updates [--update ids | --all]"));
    Console.WriteLine(L.T("      programs with a newer version in winget; without options, lists them"));
    Console.WriteLine(L.T("  otune monitor [--minutes N] [--history]"));
    Console.WriteLine(L.T("      watches processor, memory and disk and records spikes with the program behind them"));
    Console.WriteLine(L.T("  otune health [--no-install]  health of each disk (S.M.A.R.T.), remaining life and firmware app"));
    Console.WriteLine(L.T("  otune health --check         compares with the last check and shows a notification if it got worse"));
    Console.WriteLine(L.T("  otune optimize [--dry-run] [--letter CD] [--compact-os] [--limit-restore-points]"));
    Console.WriteLine(L.T("      TRIM on SSDs, defragmentation on HDDs, turns on TRIM and automatic optimization if they are off."));
    Console.WriteLine(L.T("      --compact-os: Compact OS (2 to 4 GB). --limit-restore-points: 5% cap for restore points."));
    Console.WriteLine(L.T("  otune speed [--letter C] [--mb 1024]"));
    Console.WriteLine(L.T("      read and write (sequential and random 4K) using a temporary file deleted at the end"));
    Console.WriteLine(L.T("  otune space [folder]        what takes the most space inside the folder (default: C:\\)"));
    Console.WriteLine();
    Console.WriteLine(L.T("  --lang en|pt-BR               interface language (default: app setting, then the Windows language)"));
    Console.WriteLine();
    Console.WriteLine(L.F("Groups: {0}", string.Join(", ", ScanEngine.AllScanners.Select(s => s.Id))));
    return 0;
}

static string ModeText(RemovalMode mode) => mode switch
{
    RemovalMode.RecycleBin => L.T("to the Recycle Bin"),
    RemovalMode.Quarantine => L.T("to quarantine"),
    _ => L.T("deleted"),
};

static string Trim(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

internal sealed class Options
{
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }
            var key = args[i][2..];
            string? value = null;
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[++i];
            }
            o.values[key] = value;
        }
        return o;
    }

    public bool Has(string key) => values.ContainsKey(key);

    public string? Get(string key) => values.GetValueOrDefault(key);
}
