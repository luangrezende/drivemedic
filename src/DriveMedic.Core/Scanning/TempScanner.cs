using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Windows temp files, error reports and shader caches. One item per location, with the
/// whole contents; files modified in the last 24 h stay (they may be in use).</summary>
public sealed class TempScanner : IScanner
{
    private sealed record Spot(string Template, string Label, string Why, bool Admin, bool KeepRecent);

    private static Spot[] Spots() =>
    [
        new(@"%TEMP%", L.T("Your temp files"),
            L.T("Files programs created and never cleaned up. Windows recreates whatever it needs."), false, true),
        new(@"%WINDIR%\Temp", L.T("Windows temp files"), L.T("The system's temporary area."), true, true),
        new(@"%WINDIR%\SoftwareDistribution\Download", L.T("Windows Update cache"),
            L.T("Installers of updates already applied. It does not undo any update."), true, true),
        new(@"%LOCALAPPDATA%\CrashDumps", L.T("Crash dumps"),
            L.T("Copies of the memory of programs that crashed. They are only useful for debugging."), false, false),
        new(@"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive", L.T("Error reports (yours)"),
            L.T("Reports already sent to Microsoft."), false, false),
        new(@"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportQueue", L.T("Queued error reports (yours)"),
            L.T("Reports that were never sent."), false, false),
        new(@"%PROGRAMDATA%\Microsoft\Windows\WER\ReportArchive", L.T("System error reports"),
            L.T("Reports already sent to Microsoft."), true, false),
        new(@"%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue", L.T("Queued system error reports"),
            L.T("Reports that were never sent."), true, false),
        new(@"%LOCALAPPDATA%\Microsoft\Windows\INetCache", L.T("Windows internet cache"),
            L.T("Cached pages and images from old Windows components."), false, true),
        new(@"%LOCALAPPDATA%\D3DSCache", L.T("DirectX shader cache"),
            L.T("Compiled shaders. Games recreate them on first run."), false, false),
        new(@"%LOCALAPPDATA%\NVIDIA\DXCache", L.T("NVIDIA shader cache (DX)"),
            L.T("Compiled shaders. They are recreated the first time each game runs."), false, false),
        new(@"%LOCALAPPDATA%\NVIDIA\GLCache", L.T("NVIDIA shader cache (OpenGL)"),
            L.T("Compiled shaders. They are recreated when needed."), false, false),
        new(@"%LOCALAPPDATA%\AMD\DxCache", L.T("AMD shader cache"), L.T("Compiled shaders."), false, false),
        new(@"%LOCALAPPDATA%\AMD\DxcCache", L.T("AMD shader cache (DXC)"), L.T("Compiled shaders."), false, false),
    ];

    public string Id => "temp";

    public string Title => L.T("Windows temp files");

    public string Description => L.T("Junk that Windows and programs leave behind. Safe to clean.");

    public string Icon => "BroomIcon";

    public bool UseAi => false;

    public async Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var group = new FindingGroup(Id, Title, Description);
        if (ctx.Settings.OnlyExtraFolders)
        {
            group.Note = L.T("Off: the scan is limited to the extra folders.");
            return group;
        }
        progress?.Report(new ScanProgress(L.T("Measuring temp files..."), 0.1));
        var existing = Spots().Select(s => (Spot: s, Dir: ctx.Env.Expand(s.Template))).Where(x => Directory.Exists(x.Dir)).ToList();
        var cut = DateTime.Now.AddHours(-24);
        var sizes = await Task.Run(() => existing.ToDictionary(
            x => x.Dir,
            x => FileOps.Measure(x.Dir, ctx.MeasureBudget, x.Spot.KeepRecent ? cut : null, ct),
            StringComparer.OrdinalIgnoreCase), ct).ConfigureAwait(false);

        foreach (var (spot, dir) in existing)
        {
            var size = sizes[dir];
            if (size.Bytes < 1_048_576)
            {
                continue;
            }
            var blocked = spot.Admin && !ctx.IsAdmin;
            group.Findings.Add(new Finding
            {
                Path = dir,
                Label = spot.Label,
                IsDirectory = true,
                SizeBytes = size.Bytes,
                SizeIsPartial = size.Partial,
                Modified = size.Newest == DateTime.MinValue ? DateTime.Now : size.Newest,
                Action = ActionKind.CleanContents,
                Targets = [dir],
                KeepNewerThan = spot.KeepRecent ? TimeSpan.FromHours(24) : TimeSpan.Zero,
                Regenerable = true,
                NeedsAdmin = spot.Admin,
                Category = L.T("Temp files"),
                Verdict = blocked ? Verdict.Review : Verdict.Discard,
                IsSelected = !blocked,
                Reason = spot.Why + (spot.KeepRecent ? " " + L.F("{0:N0} files; those from the last 24 h stay.", size.Files) : "")
                    + (blocked ? " " + L.T("Needs DriveMedic to be opened as administrator.") : ""),
            });
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("Temp files: done"), 1));
        return group;
    }
}
