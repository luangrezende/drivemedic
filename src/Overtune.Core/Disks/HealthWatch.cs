using System.Security;
using System.Text.Json;
using Overtune.Core.Scanning;
using Overtune.Core.Localization;

namespace Overtune.Core.Disks;

/// <summary>What matters when comparing each disk from one day to the next.</summary>
public sealed record DiskSnapshot(string Key, string Name, HealthLevel Level, int? LifeLeft, long? Reallocated, long? Pending,
    long? MediaErrors, int CriticalWarning);

/// <summary>Background warning: a scheduled task runs the check every day, compares it with the last saved state
/// and shows a Windows notification only when something got worse.</summary>
/// <param name="portable">Portable mode never leaves a scheduled task on the customer's PC: nothing is registered, moved or queried.</param>
public sealed class HealthWatch(ICommandRunner runner, bool portable = false)
{
    public const string TaskFolder = @"\Overtune\";

    /// <summary>Where the task lived while the app was called DriveMedic.</summary>
    public const string LegacyTaskFolder = @"\DriveMedic\";
    public const string TaskName = "Disk health";
    public const string DesktopArgument = "--check-health";
    public const int LowLifePercent = 10;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string StatePath(AppPaths paths) => Path.Combine(paths.Root, "disk-health.json");

    public static DiskSnapshot Snapshot(DiskStatus s)
    {
        var d = s.Disk;
        var serial = (s.Smart?.Serial is { Length: > 0 } ss ? ss : d.Serial).Trim();
        var model = s.Smart?.Model is { Length: > 0 } m ? m : d.Model;
        return new DiskSnapshot(serial.Length > 0 ? serial : $"{model}#{d.Number}", model, s.Health.Level, s.Health.LifeLeftPercent,
            s.Smart?.Reallocated, s.Smart?.Pending, s.Smart?.MediaErrors, s.Smart?.CriticalWarning ?? 0);
    }

    /// <summary>One message per disk that got worse. A disk with no history only warns if already critical.</summary>
    public static IReadOnlyList<string> Compare(IReadOnlyList<DiskSnapshot> before, IReadOnlyList<DiskSnapshot> now)
    {
        var messages = new List<string>();
        foreach (var n in now)
        {
            var p = before.FirstOrDefault(b => b.Key == n.Key);
            var reasons = new List<string>();
            if (p is null)
            {
                if (n.Level == HealthLevel.Critical)
                {
                    reasons.Add(L.T("is at risk of failing"));
                }
            }
            else
            {
                if (n.Level > p.Level && n.Level >= HealthLevel.Attention)
                {
                    reasons.Add(L.F("health went from “{0}” to “{1}”", LevelText(p.Level), LevelText(n.Level)));
                }
                Grew(reasons, L.T("bad sectors"), p.Reallocated, n.Reallocated);
                Grew(reasons, L.T("unstable sectors"), p.Pending, n.Pending);
                Grew(reasons, L.T("read errors"), p.MediaErrors, n.MediaErrors);
                if ((n.CriticalWarning & ~p.CriticalWarning) != 0)
                {
                    reasons.Add(L.T("the SSD itself raised a new critical warning"));
                }
                if (n.LifeLeft is <= LowLifePercent && p.LifeLeft is > LowLifePercent)
                {
                    reasons.Add(L.F("remaining life dropped to {0}%", n.LifeLeft));
                }
            }
            if (reasons.Count > 0)
            {
                messages.Add($"{n.Name}: {string.Join("; ", reasons)}.");
            }
        }
        return messages;
    }

    private static void Grew(List<string> reasons, string what, long? before, long? now)
    {
        if (now is { } n && n > (before ?? 0))
        {
            reasons.Add(L.F("{0} went up from {1:N0} to {2:N0}", what, before ?? 0, n));
        }
    }

    private static string LevelText(HealthLevel l) => l switch
    {
        HealthLevel.Critical => L.T("at risk"),
        HealthLevel.Attention => L.T("needs attention"),
        HealthLevel.Good => L.T("healthy"),
        _ => L.T("no data"),
    };

    public static IReadOnlyList<DiskSnapshot> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<DiskSnapshot>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static void Save(string path, IEnumerable<DiskSnapshot> snapshots)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snapshots.ToList(), Json));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>The daily check: reads the disks (installing nothing), compares, warns if worse and saves the new state.</summary>
    public async Task<IReadOnlyList<string>> CheckAsync(DiskService service, string statePath, CancellationToken ct)
    {
        var scan = await service.ScanAsync(allowInstall: false, null, ct).ConfigureAwait(false);
        if (scan.Disks.Count == 0)
        {
            return [];
        }
        var now = scan.Disks.Select(Snapshot).ToList();
        var messages = Compare(Load(statePath), now);
        if (messages.Count > 0)
        {
            await NotifyAsync(L.T("A disk's health got worse"), string.Join(" ", messages) + " " + L.T("Open Overtune to see."), ct).ConfigureAwait(false);
        }
        Save(statePath, now);
        return messages;
    }

    /// <summary>Windows notification through PowerShell (which already has a registered identity to show toasts).</summary>
    public Task<CommandResult> NotifyAsync(string title, string body, CancellationToken ct) =>
        PowerShell.RunAsync(runner, NotifyScript(title, body), TimeSpan.FromSeconds(30), ct);

    internal static string NotifyScript(string title, string body)
    {
        var xml = $"<toast><visual><binding template=\"ToastGeneric\"><text>{SecurityElement.Escape(title)}</text>"
            + $"<text>{SecurityElement.Escape(body)}</text></binding></visual></toast>";
        return $$"""
            $ErrorActionPreference = 'Stop'
            [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null
            [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] > $null
            $xml = New-Object Windows.Data.Xml.Dom.XmlDocument
            $xml.LoadXml({{Quote(xml)}})
            $app = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
            [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($app).Show([Windows.UI.Notifications.ToastNotification]::new($xml))
            """;
    }

    public async Task<bool?> IsScheduledAsync(CancellationToken ct)
    {
        if (portable)
        {
            return false;
        }
        var r = await PowerShell.RunAsync(runner,
            $"if (Get-ScheduledTask -TaskPath {Quote(TaskFolder)} -TaskName {Quote(TaskName)} -ErrorAction SilentlyContinue) {{ 'SCHEDULED' }} else {{ 'NOT-SCHEDULED' }}",
            TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
        var lines = PowerShell.Lines(r.Output);
        return lines.Contains("NOT-SCHEDULED") ? false
            : lines.Contains("SCHEDULED") ? true
            : null;
    }

    /// <summary>Every day at noon; if the PC was off, it runs as soon as possible. With administrator rights it runs
    /// elevated to read the full S.M.A.R.T.</summary>
    public Task<CommandResult> ScheduleAsync(string exePath, bool elevated, CancellationToken ct) =>
        portable ? NotInPortable() : PowerShell.RunAsync(runner, ScheduleScript(exePath, elevated), TimeSpan.FromSeconds(60), ct);

    public static string PortableNote => L.T("Not available in portable mode: it would leave a scheduled task on this PC.");

    private static Task<CommandResult> NotInPortable() => Task.FromResult(new CommandResult(1, PortableNote, false));

    internal static string ScheduleScript(string exePath, bool elevated) => $"""
        $ErrorActionPreference = 'Stop'
        {Register(exePath, elevated ? "Highest" : "Limited")}
        'SCHEDULED'
        """;

    /// <summary>Moves the daily check scheduled under the old name to this app, with the same run level. True when
    /// moved, null when there was nothing to move, false when it failed (the old task is then left as it was).</summary>
    public async Task<bool?> MoveLegacyTaskAsync(string exePath, CancellationToken ct)
    {
        if (portable)
        {
            return null;
        }
        var r = await PowerShell.RunAsync(runner, MoveLegacyScript(exePath), TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
        var lines = PowerShell.Lines(r.Output);
        return lines.Contains("MOVED") ? true
            : lines.Contains("NO-LEGACY") ? null
            : false;
    }

    // The new task is registered before the old one goes, so a failure never leaves the PC without the check.
    internal static string MoveLegacyScript(string exePath) => $$"""
        $ErrorActionPreference = 'Stop'
        $old = Get-ScheduledTask -TaskPath {{Quote(LegacyTaskFolder)}} -TaskName {{Quote(TaskName)}} -ErrorAction SilentlyContinue
        if (-not $old) { 'NO-LEGACY'; return }
        $level = $old.Principal.RunLevel
        {{Register(exePath, "$level")}}
        Unregister-ScheduledTask -TaskPath {{Quote(LegacyTaskFolder)}} -TaskName {{Quote(TaskName)}} -Confirm:$false
        'MOVED'
        """;

    private static string Register(string exePath, string runLevel) => $"""
        $action = New-ScheduledTaskAction -Execute {Quote(exePath)} -Argument {Quote(DesktopArgument)}
        $trigger = New-ScheduledTaskTrigger -Daily -At 12:00
        $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
        $principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel {runLevel}
        Register-ScheduledTask -TaskPath {Quote(TaskFolder)} -TaskName {Quote(TaskName)} -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force > $null
        """;

    public Task<CommandResult> UnscheduleAsync(CancellationToken ct) =>
        portable ? NotInPortable() : PowerShell.RunAsync(runner,
            $"$ErrorActionPreference = 'Stop'; Unregister-ScheduledTask -TaskPath {Quote(TaskFolder)} -TaskName {Quote(TaskName)} -Confirm:$false",
            TimeSpan.FromSeconds(30), ct);

    private static string Quote(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
}
