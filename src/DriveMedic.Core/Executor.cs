using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Core;

public sealed record ItemResult(Finding Finding, bool Ok, long FreedBytes, string Message);

public sealed class ExecutionReport
{
    public required string Batch { get; init; }

    public List<ItemResult> Items { get; } = [];

    /// <summary>Bytes actually deleted (file by file).</summary>
    public long FreedBytes => Items.Sum(i => i.FreedBytes);

    /// <summary>Went to quarantine or the Recycle Bin: still use disk space until emptied.</summary>
    public long ParkedBytes { get; set; }

    public int Moved { get; set; }

    public long FreeBefore { get; init; }

    public long FreeAfter { get; set; }

    /// <summary>How much free space the system drive gained (includes actions such as DISM and compaction).</summary>
    public long FreeGained => Math.Max(0, FreeAfter - FreeBefore);

    public int Failed => Items.Count(i => !i.Ok);
}

/// <summary>Runs the cleanup. Caches and regenerable artifacts are always deleted outright (sending 20 GB of cache to the
/// Recycle Bin frees nothing); personal files follow the chosen mode.</summary>
public sealed class Executor(ScanContext ctx)
{
    private readonly Journal journal = new(ctx.App);

    public async Task<ExecutionReport> RunAsync(IEnumerable<Finding> findings, RemovalMode mode, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var list = Order(findings).ToList();
        var drive = ctx.Env.SystemDrive;
        var report = new ExecutionReport
        {
            Batch = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture),
            FreeBefore = FileOps.FreeSpace(drive),
        };
        for (var i = 0; i < list.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = list[i];
            progress?.Report(new ScanProgress(L.F("Cleaning {0}...", f.DisplayName), (double)i / list.Count));
            ItemResult result;
            try
            {
                result = f.Action == ActionKind.Special
                    ? await RunSpecialAsync(f, report, ct).ConfigureAwait(false)
                    : await Task.Run(() => RunFile(f, mode, report, ct), ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or UnsafePathException or InvalidOperationException)
            {
                result = new ItemResult(f, false, 0, e.Message);
            }
            report.Items.Add(result);
        }
        report.FreeAfter = FileOps.FreeSpace(drive);
        progress?.Report(new ScanProgress(L.T("Done"), 1));
        return report;
    }

    /// <summary>Recycle Bin first (otherwise it would empty what we just sent there), Docker before compacting its
    /// disk, and the slow actions last.</summary>
    public static IEnumerable<Finding> Order(IEnumerable<Finding> findings) => findings.OrderBy(f => f.SpecialId switch
    {
        SystemActionsScanner.RecycleBin => 0,
        "" => 1,
        SystemActionsScanner.DockerPrune => 2,
        SystemActionsScanner.VhdxCompact => 3,
        _ => 4,
    });

    private async Task<ItemResult> RunSpecialAsync(Finding f, ExecutionReport report, CancellationToken ct)
    {
        var before = f.SpecialId == SystemActionsScanner.VhdxCompact ? FileOps.FreeSpace(f.Path) : FileOps.FreeSpace(ctx.Env.SystemDrive);
        var (ok, message) = await SystemActionsScanner.RunAsync(f, ctx, ct).ConfigureAwait(false);
        var after = f.SpecialId == SystemActionsScanner.VhdxCompact ? FileOps.FreeSpace(f.Path) : FileOps.FreeSpace(ctx.Env.SystemDrive);
        var freed = ok ? Math.Max(0, after - before) : 0;
        if (ok)
        {
            Log(report, f, JournalAction.Special, null, freed);
        }
        return new ItemResult(f, ok, freed, message);
    }

    private ItemResult RunFile(Finding f, RemovalMode mode, ExecutionReport report, CancellationToken ct)
    {
        switch (f.Action)
        {
            case ActionKind.CleanContents:
                {
                    var outcome = new DeleteOutcome();
                    DateTime? cut = f.KeepNewerThan > TimeSpan.Zero ? DateTime.Now - f.KeepNewerThan : null;
                    foreach (var target in Targets(f))
                    {
                        ctx.Safety.AssertSafeToEmpty(target);
                        outcome.Add(FileOps.CleanContents(target, ctx.Safety, cut, ct));
                    }
                    Log(report, f, JournalAction.Cleaned, null, outcome.FreedBytes);
                    return new ItemResult(f, true, outcome.FreedBytes, Summary(outcome));
                }
            case ActionKind.DeleteTargets:
                {
                    var outcome = new DeleteOutcome();
                    foreach (var target in Targets(f))
                    {
                        ctx.Safety.AssertSafe(target);
                        outcome.Add(FileOps.DeleteBestEffort(target, ct));
                    }
                    Log(report, f, JournalAction.Deleted, null, outcome.FreedBytes);
                    return new ItemResult(f, true, outcome.FreedBytes, Summary(outcome));
                }
            case ActionKind.Move:
                {
                    ctx.Safety.AssertSafe(f.Path);
                    if (f.Destination is null)
                    {
                        return new ItemResult(f, false, 0, L.T("No destination."));
                    }
                    var final = FileOps.MoveUnique(f.Path, Path.Combine(f.Destination, Path.GetFileName(f.Path)));
                    Log(report, f, JournalAction.Moved, final, 0);
                    report.Moved++;
                    return new ItemResult(f, true, 0, L.F("Moved to {0}", final));
                }
            default:
                return Discard(f, f.Regenerable ? RemovalMode.Delete : mode, report, ct);
        }
    }

    private ItemResult Discard(Finding f, RemovalMode mode, ExecutionReport report, CancellationToken ct)
    {
        ctx.Safety.AssertSafe(f.Path);
        if (!File.Exists(f.Path) && !Directory.Exists(f.Path))
        {
            return new ItemResult(f, true, 0, L.T("It no longer existed."));
        }
        switch (mode)
        {
            case RemovalMode.RecycleBin:
                FileOps.SendToRecycleBin(f.Path);
                Log(report, f, JournalAction.RecycleBin, null, f.SizeBytes);
                report.ParkedBytes += f.SizeBytes;
                return new ItemResult(f, true, 0, L.T("In the Recycle Bin."));
            case RemovalMode.Quarantine:
                var dest = FileOps.MoveUnique(f.Path, Path.Combine(ctx.App.Quarantine, report.Batch, Path.GetFileName(f.Path)));
                Log(report, f, JournalAction.Quarantined, dest, f.SizeBytes);
                report.ParkedBytes += f.SizeBytes;
                return new ItemResult(f, true, 0, L.T("In quarantine."));
            default:
                var outcome = FileOps.DeleteBestEffort(f.Path, ct);
                Log(report, f, JournalAction.Deleted, null, outcome.FreedBytes);
                var ok = outcome.SkippedInUse == 0;
                return new ItemResult(f, ok, outcome.FreedBytes, ok ? L.T("Deleted.") : Summary(outcome));
        }
    }

    private IEnumerable<string> Targets(Finding f) =>
        (f.Targets.Count > 0 ? f.Targets : [f.Path]).Where(t => Directory.Exists(t) || File.Exists(t));

    private void Log(ExecutionReport report, Finding f, JournalAction action, string? destination, long size) =>
        journal.Append(new JournalEntry
        {
            Batch = report.Batch,
            Action = action,
            Source = f.Path,
            Destination = destination,
            Size = size,
            Category = f.Category,
            Reason = f.DisplayName,
        });

    private static string Summary(DeleteOutcome o)
    {
        var parts = new List<string> { L.F("{0} freed", Bytes.Format(o.FreedBytes)) };
        if (o.SkippedInUse > 0)
        {
            parts.Add(L.F("{0:N0} in use were left", o.SkippedInUse));
        }
        if (o.SkippedRecent > 0)
        {
            parts.Add(L.F("{0:N0} recent were left", o.SkippedRecent));
        }
        return string.Join("; ", parts) + ".";
    }
}
