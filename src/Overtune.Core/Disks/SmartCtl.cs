using System.Text.Json;
using Overtune.Core.Scanning;

namespace Overtune.Core.Disks;

/// <summary>Reads S.M.A.R.T. with smartctl (smartmontools), which understands NVMe, SATA and most USB enclosures.</summary>
/// <param name="bundled">Portable mode: the smartctl.exe on the stick, tried first.</param>
public sealed class SmartCtl(ICommandRunner runner, string? bundled = null)
{
    private const long GiB = 1024L * 1024 * 1024;

    public const string WingetId = "smartmontools.smartmontools";

    public static string InstalledPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "smartmontools", "bin", "smartctl.exe");

    public string? Find()
    {
        string[] candidates =
        [
            InstalledPath,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "smartmontools", "bin", "smartctl.exe"),
        ];
        if (bundled is not null && runner.Exists(bundled))
        {
            return bundled;
        }
        return candidates.FirstOrDefault(runner.Exists) ?? (runner.Exists("smartctl") ? "smartctl" : null);
    }

    /// <summary>S.M.A.R.T. of each disk, by its Windows position (PhysicalDriveN). Needs administrator.</summary>
    public async Task<Dictionary<int, SmartData>> ReadAllAsync(string exe, IEnumerable<int> diskNumbers, CancellationToken ct)
    {
        var types = ParseScan((await runner.RunAsync(exe, "--scan -j", TimeSpan.FromSeconds(30), ct).ConfigureAwait(false)).Output);
        var result = new Dictionary<int, SmartData>();
        foreach (var n in diskNumbers)
        {
            var type = types.TryGetValue(n, out var t) ? $" -d {t}" : "";
            var run = await runner.RunAsync(exe, $"-a -j{type} /dev/pd{n}", TimeSpan.FromSeconds(45), ct).ConfigureAwait(false);
            if (Parse(run.Output) is { } data)
            {
                result[n] = data;
            }
        }
        return result;
    }

    /// <summary>"--scan -j" returns /dev/sda.. with the type (nvme, sat...). sda = PhysicalDrive0.</summary>
    public static Dictionary<int, string> ParseScan(string json)
    {
        var map = new Dictionary<int, string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("devices", out var devices) || devices.ValueKind != JsonValueKind.Array)
            {
                return map;
            }
            foreach (var d in devices.EnumerateArray())
            {
                var name = d.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                var type = d.TryGetProperty("type", out var tp) ? tp.GetString() ?? "" : "";
                if (DiskNumber(name) is { } n && type.Length > 0)
                {
                    map[n] = type;
                }
            }
        }
        catch (JsonException)
        {
            // unexpected output: go on without a type, smartctl detects it by itself
        }
        return map;
    }

    internal static int? DiskNumber(string name)
    {
        if (name.StartsWith("/dev/pd", StringComparison.Ordinal) && int.TryParse(name[7..], out var pd))
        {
            return pd;
        }
        if (name.StartsWith("/dev/sd", StringComparison.Ordinal) && name.Length > 7 && name[7..].All(char.IsAsciiLetterLower))
        {
            var n = 0;
            foreach (var c in name[7..])
            {
                n = (n * 26) + (c - 'a' + 1);
            }
            return n - 1;
        }
        return null;
    }

    /// <summary>Parses "smartctl -a -j". Null when nothing useful came back (no permission, unsupported disk).</summary>
    public static SmartData? Parse(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
        using (doc)
        {
            var r = doc.RootElement;
            if (!r.TryGetProperty("model_name", out _) && !r.TryGetProperty("nvme_smart_health_information_log", out _)
                && !r.TryGetProperty("ata_smart_attributes", out _))
            {
                return null;
            }
            var data = new SmartData
            {
                Model = Str(r, "model_name"),
                Serial = Str(r, "serial_number"),
                Firmware = Str(r, "firmware_version"),
                Protocol = r.TryGetProperty("device", out var dev) ? Str(dev, "protocol") : "",
                Passed = r.TryGetProperty("smart_status", out var st) && st.TryGetProperty("passed", out var p) ? p.GetBoolean() : null,
                Temperature = r.TryGetProperty("temperature", out var temp) ? (int?)Long(temp, "current") : null,
                PowerOnHours = r.TryGetProperty("power_on_time", out var pot) ? Long(pot, "hours") : null,
                PowerCycles = Long(r, "power_cycle_count"),
                RotationRate = (int?)Long(r, "rotation_rate"),
            };
            if (r.TryGetProperty("nvme_smart_health_information_log", out var nvme))
            {
                // data_units: each unit is 1000 sectors of 512 bytes (NVMe specification).
                data = data with
                {
                    CriticalWarning = (int)(Long(nvme, "critical_warning") ?? 0),
                    Temperature = data.Temperature ?? (int?)Long(nvme, "temperature"),
                    AvailableSpare = (int?)Long(nvme, "available_spare"),
                    SpareThreshold = (int?)Long(nvme, "available_spare_threshold"),
                    PercentUsed = (int?)Long(nvme, "percentage_used"),
                    BytesWritten = Long(nvme, "data_units_written") * 512_000,
                    BytesRead = Long(nvme, "data_units_read") * 512_000,
                    PowerOnHours = data.PowerOnHours ?? Long(nvme, "power_on_hours"),
                    PowerCycles = data.PowerCycles ?? Long(nvme, "power_cycles"),
                    UnsafeShutdowns = Long(nvme, "unsafe_shutdowns"),
                    MediaErrors = Long(nvme, "media_errors"),
                    WarningTempMinutes = Long(nvme, "warning_temp_time"),
                    RotationRate = data.RotationRate ?? 0,
                };
            }
            if (r.TryGetProperty("ata_smart_attributes", out var ata) && ata.TryGetProperty("table", out var table))
            {
                data = WithAta(data, table);
            }
            return data;
        }
    }

    private static SmartData WithAta(SmartData data, JsonElement table)
    {
        int? life = null;
        long? written = null;
        foreach (var a in table.EnumerateArray())
        {
            var id = (int)(Long(a, "id") ?? 0);
            var name = Str(a, "name");
            var value = (int?)Long(a, "value");
            var raw = a.TryGetProperty("raw", out var rw) ? Long(rw, "value") : null;
            switch (id)
            {
                case 5:
                    data = data with { Reallocated = raw };
                    break;
                case 197:
                    data = data with { Pending = raw };
                    break;
                case 198:
                    data = data with { Uncorrectable = raw };
                    break;
                case 199:
                    data = data with { CrcErrors = raw };
                    break;
                case 9 when data.PowerOnHours is null:
                    data = data with { PowerOnHours = raw };
                    break;
                // Remaining life (normalized value: 100 = new) under the names each vendor uses.
                case 169 or 177 or 202 or 231 or 233 when life is null && value is { } v && v <= 100:
                    life = v;
                    break;
                case 241 or 246 when written is null && raw is { } w:
                    written = name.Contains("GiB", StringComparison.OrdinalIgnoreCase) ? w * GiB
                        : name.Contains("32MiB", StringComparison.OrdinalIgnoreCase) ? w * 32 * 1024 * 1024
                        : w * 512;
                    break;
                case 194 when data.Temperature is null && raw is { } t:
                    data = data with { Temperature = (int)(t & 0xFF) };
                    break;
            }
        }
        return data with
        {
            PercentUsed = data.PercentUsed ?? (life is { } l ? 100 - l : null),
            BytesWritten = data.BytesWritten ?? written,
        };
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    private static long? Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;
}
