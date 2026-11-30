using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DriveMedic.Core.Scanning;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

public enum FsCheck
{
    Unknown,
    NoErrors,
    NeedsSpotFix,
    NeedsFullRepair,
}

public sealed record VolumeOptimization(VolumeInfo Volume, DiskKind Kind, DateTime? LastOptimized, int? Fragmentation)
{
    /// <summary>SSD: TRIM more than 30 days ago (or never). HDD: more than 10% fragmented.</summary>
    public bool Recommended => Kind == DiskKind.Hdd
        ? Fragmentation is > 10 || Fragmentation is null && IsStale
        : IsStale;

    private bool IsStale => LastOptimized is not { } last || DateTime.UtcNow - last > TimeSpan.FromDays(30);

    public string ActionName => Kind == DiskKind.Hdd ? L.T("Defragment") : L.T("Optimize (TRIM)");
}

public sealed record OptimizeState(bool? TrimEnabled, bool? ScheduleEnabled, IReadOnlyList<VolumeOptimization> Volumes);

/// <summary>Optimization with Windows' own tools: defrag (TRIM on SSDs, defragmentation on HDDs),
/// fsutil (TRIM enabled), the scheduled optimization task and the file system check.</summary>
public sealed partial class Optimizer(ICommandRunner runner)
{
    public const string ScheduledTask = @"\Microsoft\Windows\Defrag\ScheduledDefrag";

    private const string StateScript = """
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        $ProgressPreference = 'SilentlyContinue'
        $ErrorActionPreference = 'SilentlyContinue'
        $trim = (fsutil behavior query DisableDeleteNotify) -join "`n"
        $task = Get-ScheduledTask -TaskPath '\Microsoft\Windows\Defrag\' -TaskName 'ScheduledDefrag'
        $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Microsoft-Windows-Defrag'; Id = 258 } -MaxEvents 300 |
          ForEach-Object { [pscustomobject]@{ Time = $_.TimeCreated.ToUniversalTime().ToString('o'); Message = $_.Message } })
        [pscustomobject]@{ Trim = $trim; Task = [string]$task.State; Events = $events } | ConvertTo-Json -Depth 3 -Compress
        """;

    public async Task<OptimizeState> LoadAsync(IReadOnlyList<PhysicalDiskInfo> disks, bool analyzeHdd, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync(runner, StateScript, TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
        var state = ParseState(r.Output, disks);
        if (!analyzeHdd)
        {
            return state;
        }
        var volumes = new List<VolumeOptimization>();
        foreach (var v in state.Volumes)
        {
            if (v.Kind == DiskKind.Hdd)
            {
                var a = await runner.RunAsync("defrag.exe", $"{v.Volume.Letter}: /A /U", TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
                volumes.Add(v with { Fragmentation = ParseFragmentation(a.Output) });
            }
            else
            {
                volumes.Add(v);
            }
        }
        return state with { Volumes = volumes };
    }

    public static OptimizeState ParseState(string output, IReadOnlyList<PhysicalDiskInfo> disks)
    {
        bool? trim = null;
        bool? schedule = null;
        var last = new Dictionary<char, DateTime>();
        if (PowerShell.FirstJsonLine(output) is { } json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("Trim", out var t) && t.ValueKind == JsonValueKind.String
                && TrimRegex().Match(t.GetString() ?? "") is { Success: true } m)
            {
                trim = m.Groups[1].Value == "0";
            }
            if (root.TryGetProperty("Task", out var task) && task.GetString() is { Length: > 0 } st)
            {
                schedule = !st.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
            }
            if (root.TryGetProperty("Events", out var events))
            {
                var list = events.ValueKind == JsonValueKind.Array ? events.EnumerateArray().ToList()
                    : events.ValueKind == JsonValueKind.Object ? [events] : [];
                foreach (var e in list)
                {
                    var message = e.TryGetProperty("Message", out var msg) ? msg.GetString() ?? "" : "";
                    if (!e.TryGetProperty("Time", out var time)
                        || !DateTime.TryParse(time.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when))
                    {
                        continue;
                    }
                    foreach (Match v in VolumeRegex().Matches(message))
                    {
                        var letter = char.ToUpperInvariant(v.Groups[1].Value[0]);
                        if (!last.TryGetValue(letter, out var prev) || when > prev)
                        {
                            last[letter] = when.ToUniversalTime();
                        }
                    }
                }
            }
        }
        var volumes = disks.SelectMany(d => d.Volumes.Select(v => new VolumeOptimization(v, d.Kind,
            last.TryGetValue(v.Letter, out var when) ? when : null, null))).ToList();
        return new OptimizeState(trim, schedule, volumes);
    }

    /// <summary>"Total fragmented space = 7%" (or the same line in any other Windows language).</summary>
    public static int? ParseFragmentation(string output) =>
        FragRegex().Match(output) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? n : null;

    /// <summary>defrag /O picks by itself: TRIM on SSDs, defragmentation on HDDs. Needs administrator.</summary>
    public async Task<CommandResult> OptimizeAsync(char letter, CancellationToken ct) =>
        await runner.RunAsync("defrag.exe", $"{letter}: /O /U", TimeSpan.FromHours(3), ct).ConfigureAwait(false);

    public Task<CommandResult> EnableTrimAsync(CancellationToken ct) =>
        runner.RunAsync("fsutil.exe", "behavior set DisableDeleteNotify NTFS 0", TimeSpan.FromSeconds(30), ct);

    public Task<CommandResult> EnableScheduleAsync(CancellationToken ct) =>
        runner.RunAsync("schtasks.exe", $"/Change /TN \"{ScheduledTask}\" /ENABLE", TimeSpan.FromSeconds(30), ct);

    /// <summary>Online check (the disk stays in use). Read-only; fixes nothing.</summary>
    public async Task<FsCheck> CheckFileSystemAsync(char letter, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync(runner,
            $"$ProgressPreference='SilentlyContinue'; [string](Repair-Volume -DriveLetter {letter} -Scan)", TimeSpan.FromHours(1), ct).ConfigureAwait(false);
        return ParseFsCheck(r.Output);
    }

    /// <summary>Quick fix of what the check found. On the Windows disk it may wait for the next restart.</summary>
    public async Task<FsCheck> SpotFixAsync(char letter, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync(runner,
            $"$ProgressPreference='SilentlyContinue'; [string](Repair-Volume -DriveLetter {letter} -SpotFix)", TimeSpan.FromHours(1), ct).ConfigureAwait(false);
        return ParseFsCheck(r.Output);
    }

    public static FsCheck ParseFsCheck(string output) => output switch
    {
        _ when output.Contains("NoErrorsFound", StringComparison.OrdinalIgnoreCase) => FsCheck.NoErrors,
        _ when output.Contains("SpotFixNeeded", StringComparison.OrdinalIgnoreCase) => FsCheck.NeedsSpotFix,
        _ when output.Contains("FullRepairNeeded", StringComparison.OrdinalIgnoreCase) => FsCheck.NeedsFullRepair,
        _ when output.Contains("ScanNeeded", StringComparison.OrdinalIgnoreCase) => FsCheck.NeedsSpotFix,
        _ => FsCheck.Unknown,
    };

    [GeneratedRegex(@"NTFS\s+DisableDeleteNotify\s*=\s*(\d)", RegexOptions.IgnoreCase)]
    private static partial Regex TrimRegex();

    [GeneratedRegex(@"\(([A-Za-z]):\)")]
    private static partial Regex VolumeRegex();

    [GeneratedRegex(@"(?im)^.*fragment[^\r\n]*?(\d+)\s*%")]
    private static partial Regex FragRegex();
}
