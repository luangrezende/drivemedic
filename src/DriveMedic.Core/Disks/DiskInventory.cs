using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Core.Disks;

/// <summary>Lists physical disks and volumes through the Windows Storage module (the same one behind Disk Management).</summary>
public static class DiskInventory
{
    private const string Script = """
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        $ProgressPreference = 'SilentlyContinue'
        $ErrorActionPreference = 'SilentlyContinue'
        $disks = @(Get-PhysicalDisk | ForEach-Object {
          $d = $_; $r = $d | Get-StorageReliabilityCounter
          [pscustomobject]@{ Number = [int]$d.DeviceId; Model = $d.FriendlyName; Serial = ($d.SerialNumber -replace '\s+$',''); Media = [string]$d.MediaType
            Bus = [string]$d.BusType; Size = [int64]$d.Size; Firmware = $d.FirmwareVersion; Health = [string]$d.HealthStatus
            Status = (@($d.OperationalStatus) -join ', '); Temperature = $r.Temperature; Wear = $r.Wear; PowerOnHours = $r.PowerOnHours
            ReadErrors = $r.ReadErrorsUncorrected; WriteErrors = $r.WriteErrorsUncorrected }
        })
        $vols = @(Get-Partition | Where-Object DriveLetter | ForEach-Object { $v = $_ | Get-Volume
          [pscustomobject]@{ Disk = [int]$_.DiskNumber; Letter = [string]$_.DriveLetter; Label = $v.FileSystemLabel; FileSystem = $v.FileSystem
            Size = [int64]$v.Size; Free = [int64]$v.SizeRemaining; Health = [string]$v.HealthStatus } })
        [pscustomobject]@{ Disks = $disks; Volumes = $vols } | ConvertTo-Json -Depth 4 -Compress
        """;

    public static async Task<IReadOnlyList<PhysicalDiskInfo>> ReadAsync(ICommandRunner runner, CancellationToken ct)
    {
        var result = await PowerShell.RunAsync(runner, Script, TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
        return Parse(result.Output);
    }

    /// <summary>Reads the script's JSON. Ignores anything before it (PowerShell sometimes emits progress CLIXML).</summary>
    public static IReadOnlyList<PhysicalDiskInfo> Parse(string output)
    {
        var json = PowerShell.FirstJsonLine(output);
        if (json is null)
        {
            return [];
        }
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var volumes = Items(root, "Volumes").Select(v => new VolumeInfo(
            Int(v, "Disk") ?? -1,
            Str(v, "Letter") is { Length: > 0 } l ? char.ToUpperInvariant(l[0]) : '?',
            Str(v, "Label"),
            Str(v, "FileSystem"),
            Long(v, "Size") ?? 0,
            Long(v, "Free") ?? 0,
            Str(v, "Health"))).ToList();

        return [.. Items(root, "Disks").Select(d =>
        {
            var number = Int(d, "Number") ?? -1;
            return new PhysicalDiskInfo
            {
                Number = number,
                Model = Str(d, "Model").Trim(),
                Serial = Str(d, "Serial").Trim(),
                Kind = Str(d, "Media") switch
                {
                    "SSD" => DiskKind.Ssd,
                    "HDD" => DiskKind.Hdd,
                    _ => Str(d, "Bus").Equals("NVMe", StringComparison.OrdinalIgnoreCase) ? DiskKind.Ssd : DiskKind.Unknown,
                },
                Bus = Str(d, "Bus"),
                Size = Long(d, "Size") ?? 0,
                Firmware = Str(d, "Firmware").Trim(),
                WindowsHealth = Str(d, "Health"),
                OperationalStatus = Str(d, "Status"),
                Temperature = Int(d, "Temperature") is > 0 and var t ? t : null,
                Wear = Int(d, "Wear"),
                PowerOnHours = Long(d, "PowerOnHours"),
                ReadErrors = Long(d, "ReadErrors"),
                WriteErrors = Long(d, "WriteErrors"),
                Volumes = [.. volumes.Where(v => v.Disk == number).OrderBy(v => v.Letter)],
            };
        }).OrderBy(d => d.Number)];
    }

    /// <summary>ConvertTo-Json turns a one-item array into an object; accepts both.</summary>
    private static IEnumerable<JsonElement> Items(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var e))
        {
            return [];
        }
        return e.ValueKind switch
        {
            JsonValueKind.Array => e.EnumerateArray().ToList(),
            JsonValueKind.Object => [e],
            _ => [],
        };
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static long? Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;

    private static int? Int(JsonElement e, string name) => Long(e, name) is { } n ? (int)n : null;
}

/// <summary>Runs scripts in Windows PowerShell without quoting problems (-EncodedCommand) and finds the JSON in the output.</summary>
public static partial class PowerShell
{
    public static Task<CommandResult> RunAsync(ICommandRunner runner, string script, TimeSpan timeout, CancellationToken ct)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return runner.RunAsync("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded, timeout, ct);
    }

    public static string? FirstJsonLine(string output) =>
        output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith('{') || l.StartsWith('['));

    /// <summary>The output lines without Windows PowerShell's CLIXML progress records, which repeat the script text
    /// and can run into the next line of real output.</summary>
    public static IReadOnlyList<string> Lines(string output) =>
        [.. Clixml().Replace(output, "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];

    [GeneratedRegex(@"#< CLIXML|<Objs\b.*?</Objs>", RegexOptions.Singleline)]
    private static partial Regex Clixml();
}
