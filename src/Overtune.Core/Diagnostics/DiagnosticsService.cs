using System.Globalization;
using System.Text.Json;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Core.Diagnostics;

/// <summary>Reads what Windows already records (event log, devices, battery, disk health, free space) and runs the
/// rules over it. Read-only: nothing on the PC changes.</summary>
public sealed class DiagnosticsService(ICommandRunner runner, bool isAdmin)
{
    public const int DefaultDays = 30;

    /// <summary>Event log sources the rules use, as provider = event ids. Missing providers are fine: the XPath query
    /// does not check them (a FilterHashtable query fails on the first unknown provider).</summary>
    internal static readonly (string Provider, int[] Ids)[] SystemSources =
    [
        (IssueRules.KernelPower, [41]),
        (IssueRules.EventLog, [6008]),
        (IssueRules.BugCheck, [1001]),
        (IssueRules.Display, [4101]),
        (IssueRules.Disk, [7, 11, 51, 153]),
        ("Ntfs", [55]),
        ("Microsoft-Windows-Ntfs", [55]),
        ("storahci", [129]),
        ("stornvme", [129]),
        ("iaStorA", [129]),
        ("iaStorAC", [129]),
        ("iaStorAVC", [129]),
        (IssueRules.ServiceControl, [7031, 7034]),
        (IssueRules.LowMemory, [2004]),
        (IssueRules.Whea, [17, 18, 19, 47]),
    ];

    internal static string Script(int days)
    {
        var ms = (long)days * 86_400_000;
        var system = string.Join(" or ", SystemSources.Select(s =>
            $"(Provider[@Name='{s.Provider}'] and ({string.Join(" or ", s.Ids.Select(i => $"EventID={i}"))}))"));
        return $$"""
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            $ProgressPreference = 'SilentlyContinue'
            $ErrorActionPreference = 'SilentlyContinue'
            $sys = "*[System[({{system}}) and TimeCreated[timediff(@SystemTime) <= {{ms}}]]]"
            $app = "*[System[((Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002)) and TimeCreated[timediff(@SystemTime) <= {{ms}}]]]"
            function Read-Events($log, $query, $max) {
              @(Get-WinEvent -LogName $log -FilterXPath $query -MaxEvents $max | ForEach-Object {
                [pscustomobject]@{ P = $_.ProviderName; I = $_.Id; T = $_.TimeCreated.ToUniversalTime().ToString('o')
                  A = @($_.Properties | Select-Object -First 30 | ForEach-Object {
                    $s = [string]$_.Value; if ($s.Length -gt 200) { $s.Substring(0, 200) } else { $s } }) } })
            }
            $events = @(Read-Events 'System' $sys 3000) + @(Read-Events 'Application' $app 1000)
            $devices = @(Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' | ForEach-Object {
              [pscustomobject]@{ N = [string]$_.Name; K = [string]$_.PNPClass; C = [int]$_.ConfigManagerErrorCode } })
            $design = [int64]0; $full = [int64]0
            Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData | ForEach-Object { $design += [int64]$_.DesignedCapacity }
            Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity | ForEach-Object { $full += [int64]$_.FullChargedCapacity }
            ConvertTo-Json -InputObject ([pscustomobject]@{ E = $events; D = $devices; B = [pscustomobject]@{ D = [string]$design; F = [string]$full } }) -Compress -Depth 5
            """;
    }

    public async Task<DiagnosticReport> RunAsync(int days, string systemDrive, IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report(L.T("Reading what Windows recorded..."));
        var recordsTask = PowerShell.RunAsync(runner, Script(days), TimeSpan.FromMinutes(2), ct);

        progress?.Report(L.T("Checking the disks..."));
        IReadOnlyList<DiskHealthFact> disks = [];
        try
        {
            var scan = await new DiskService(runner, isAdmin, PortableLayout.Current).ScanAsync(allowInstall: false, null, ct).ConfigureAwait(false);
            disks = [.. scan.Disks.Select(s => new DiskHealthFact(L.F("Disk {0} ({1})", s.Disk.Number, s.Disk.Model), s.Health.Level,
                s.Health.Notes.Where(n => n.Level >= HealthLevel.Attention).Select(n => n.Text).FirstOrDefault() ?? s.Health.Headline))];
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or JsonException)
        {
            // Disk health is one input among many; the Disks page shows the error itself.
        }

        var output = (await recordsTask.ConfigureAwait(false)).Output;
        var records = Parse(output);
        var input = new DiagnosticInput(records?.Events ?? [], records?.Devices ?? [], records?.Battery, disks, ReadSystem(systemDrive));
        return new DiagnosticReport(IssueRules.Analyze(input, days), days)
        {
            Note = records is null ? L.T("Could not read the Windows event log. The list below may be incomplete.") : null,
        };
    }

    private static SystemFacts? ReadSystem(string systemDrive)
    {
        try
        {
            var drive = new DriveInfo(systemDrive);
            return new SystemFacts(TimeSpan.FromMilliseconds(Environment.TickCount64), drive.Name.TrimEnd('\\'), drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public sealed record Records(IReadOnlyList<EventRecord> Events, IReadOnlyList<DeviceProblem> Devices, BatteryCapacity? Battery);

    /// <summary>Reads the script's JSON. Null when there is none (PowerShell failed).</summary>
    public static Records? Parse(string output)
    {
        if (PowerShell.FirstJsonLine(output) is not { } json)
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var events = new List<EventRecord>();
            foreach (var e in Items(root, "E"))
            {
                if (!DateTime.TryParse(Text(e, "T"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
                {
                    continue;
                }
                events.Add(new EventRecord(Text(e, "P"), Number(e, "I"), time.ToUniversalTime(), [.. Items(e, "A").Select(a => a.ValueKind == JsonValueKind.String ? a.GetString() ?? "" : a.ToString())]));
            }
            var devices = Items(root, "D").Select(d => new DeviceProblem(Text(d, "N"), Text(d, "K"), Number(d, "C"))).ToList();
            BatteryCapacity? battery = null;
            if (root.TryGetProperty("B", out var b)
                && long.TryParse(Text(b, "D"), CultureInfo.InvariantCulture, out var designed)
                && long.TryParse(Text(b, "F"), CultureInfo.InvariantCulture, out var full)
                && designed > 0 && full > 0)
            {
                battery = new BatteryCapacity(designed, full);
            }
            return new Records(events, devices, battery);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return [];
        }
        // ConvertTo-Json in Windows PowerShell can write a one-item array as the item itself.
        return value.ValueKind switch
        {
            JsonValueKind.Array => value.EnumerateArray().ToList(),
            JsonValueKind.Null => [],
            _ => [value],
        };
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";

    private static int Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n
            : int.TryParse(Text(e, name), CultureInfo.InvariantCulture, out var m) ? m : 0;
}
