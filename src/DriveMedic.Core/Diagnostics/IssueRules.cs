using System.Globalization;
using System.Text.RegularExpressions;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Diagnostics;

/// <summary>Turns what Windows recorded into a short list of issues, most serious first, each with advice.
/// Reads only event ids and event data (the same in every Windows language), never the localized message.</summary>
public static partial class IssueRules
{
    public const string KernelPower = "Microsoft-Windows-Kernel-Power";
    public const string EventLog = "EventLog";
    public const string BugCheck = "Microsoft-Windows-WER-SystemErrorReporting";
    public const string Display = "Display";
    public const string Disk = "disk";
    public const string ServiceControl = "Service Control Manager";
    public const string LowMemory = "Microsoft-Windows-Resource-Exhaustion-Detector";
    public const string Whea = "Microsoft-Windows-WHEA-Logger";
    public const string AppError = "Application Error";
    public const string AppHang = "Application Hang";

    /// <summary>A program or service shows up only from this many events; one crash a month is noise.</summary>
    internal const int RepeatThreshold = 3;

    private const int MaxPrograms = 6;
    private const int MaxServices = 4;

    /// <summary>Names of common stop codes. They are the same in every language, so they are not translated.</summary>
    private static readonly Dictionary<uint, string> StopCodes = new()
    {
        [0x0A] = "IRQL_NOT_LESS_OR_EQUAL",
        [0x1A] = "MEMORY_MANAGEMENT",
        [0x1E] = "KMODE_EXCEPTION_NOT_HANDLED",
        [0x3B] = "SYSTEM_SERVICE_EXCEPTION",
        [0x50] = "PAGE_FAULT_IN_NONPAGED_AREA",
        [0x7E] = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED",
        [0x9F] = "DRIVER_POWER_STATE_FAILURE",
        [0xA5] = "ACPI_BIOS_ERROR",
        [0xC2] = "BAD_POOL_CALLER",
        [0xD1] = "DRIVER_IRQL_NOT_LESS_OR_EQUAL",
        [0xEF] = "CRITICAL_PROCESS_DIED",
        [0xF4] = "CRITICAL_OBJECT_TERMINATION",
        [0x101] = "CLOCK_WATCHDOG_TIMEOUT",
        [0x116] = "VIDEO_TDR_FAILURE",
        [0x119] = "VIDEO_SCHEDULER_INTERNAL_ERROR",
        [0x124] = "WHEA_UNCORRECTABLE_ERROR",
        [0x133] = "DPC_WATCHDOG_VIOLATION",
        [0x139] = "KERNEL_SECURITY_CHECK_FAILURE",
        [0x154] = "UNEXPECTED_STORE_EXCEPTION",
        [0x1000007E] = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED_M",
        [0x1000008E] = "KERNEL_MODE_EXCEPTION_NOT_HANDLED_M",
    };

    public static IReadOnlyList<DiagnosticIssue> Analyze(DiagnosticInput input, int days)
    {
        var issues = new List<DiagnosticIssue>();
        var events = input.Events;
        Crashes(events, days, issues);
        Hardware(events, days, issues);
        Disks(events, input.Disks, days, issues);
        Programs(events, days, issues);
        Memory(events, days, issues);
        issues.AddRange(input.Devices.Select(Device).OfType<DiagnosticIssue>());
        if (Battery(input.Battery) is { } battery)
        {
            issues.Add(battery);
        }
        if (input.System is { } system)
        {
            issues.AddRange(SystemState(system));
        }
        return [.. issues.OrderByDescending(i => i.Severity).ThenByDescending(i => i.Count)];
    }

    private static void Crashes(IReadOnlyList<EventRecord> events, int days, List<DiagnosticIssue> issues)
    {
        var power = Of(events, KernelPower, 41);
        var reports = Of(events, BugCheck, 1001);
        // A blue screen leaves a report (1001) and a dirty boot (41 with the stop code). Count the reports; fall back to
        // the boots when reporting is off.
        var blue = reports.Count > 0 ? reports : power.Where(e => StopCode(e.Arg(0), decimalText: true) is > 0).ToList();
        if (blue.Count > 0)
        {
            var codes = blue.Select(e => StopCode(e.Arg(0), decimalText: e.Provider == KernelPower))
                .OfType<uint>().Distinct().Select(StopCodeName).ToList();
            issues.Add(new DiagnosticIssue("bsod", IssueSeverity.Problem, L.T("The PC crashed with a blue screen"),
                Seen(blue, days) + (codes.Count > 0 ? " " + L.F("Stop code: {0}.", string.Join(", ", codes)) : ""),
                L.T("Update Windows and the drivers, especially graphics, chipset and network. If it keeps happening, test the memory with Windows Memory Diagnostic and check the temperatures."))
            {
                Count = blue.Count,
                LastSeen = Last(blue),
                Action = IssueAction.ReliabilityMonitor,
            });
        }

        // Kernel-Power 41 with stop code 0: the PC lost power, was reset or froze. Without any 41, use EventLog 6008
        // ("the previous shutdown was unexpected") minus the blue screens.
        var off = power.Count > 0
            ? power.Where(e => StopCode(e.Arg(0), decimalText: true) is null or 0).ToList()
            : [.. Of(events, EventLog, 6008).OrderByDescending(e => e.TimeUtc).Skip(blue.Count)];
        if (off.Count > 0)
        {
            issues.Add(new DiagnosticIssue("shutdown", off.Count >= RepeatThreshold ? IssueSeverity.Problem : IssueSeverity.Attention,
                L.T("The PC turned off without shutting down properly"), Seen(off, days),
                L.T("This happens after a power cut, holding the power button or a freeze. If nobody did that, check the power supply, overheating and the drivers."))
            {
                Count = off.Count,
                LastSeen = Last(off),
                Action = IssueAction.ReliabilityMonitor,
            });
        }

        var gpu = Of(events, Display, 4101);
        if (gpu.Count > 0)
        {
            issues.Add(new DiagnosticIssue("gpu-reset", gpu.Count >= 5 ? IssueSeverity.Problem : IssueSeverity.Attention,
                L.T("The graphics driver stopped responding"), Seen(gpu, days),
                L.T("Update the graphics driver from the maker (NVIDIA, AMD or Intel). If it happens while gaming, check the graphics card temperature."))
            {
                Count = gpu.Count,
                LastSeen = Last(gpu),
                Action = IssueAction.DeviceManager,
            });
        }
    }

    private static void Hardware(IReadOnlyList<EventRecord> events, int days, List<DiagnosticIssue> issues)
    {
        var fatal = Of(events, Whea, 18);
        if (fatal.Count > 0)
        {
            issues.Add(new DiagnosticIssue("whea-fatal", IssueSeverity.Problem, L.T("The processor reported a serious hardware error"), Seen(fatal, days),
                L.T("Usually the memory, the processor or the motherboard. Undo any overclock, update the BIOS and test the memory."))
            {
                Count = fatal.Count,
                LastSeen = Last(fatal),
                Action = IssueAction.ReliabilityMonitor,
            });
        }
        var corrected = events.Where(e => e.Provider == Whea && e.Id is 17 or 19 or 47).ToList();
        if (corrected.Count > 0)
        {
            issues.Add(new DiagnosticIssue("whea-corrected", IssueSeverity.Attention, L.T("The hardware is correcting errors"), Seen(corrected, days),
                L.T("They are fixed on the fly, but many of them point to unstable memory, overclocking, overheating or a weak power supply. Undo any overclock and update the BIOS and the chipset drivers."))
            {
                Count = corrected.Count,
                LastSeen = Last(corrected),
            });
        }
    }

    private static void Disks(IReadOnlyList<EventRecord> events, IReadOnlyList<DiskHealthFact> health, int days, List<DiagnosticIssue> issues)
    {
        foreach (var d in health.Where(d => d.Level is HealthLevel.Attention or HealthLevel.Critical))
        {
            issues.Add(new DiagnosticIssue("disk-health:" + d.Name, d.Level == HealthLevel.Critical ? IssueSeverity.Problem : IssueSeverity.Attention,
                L.F("{0} needs attention", d.Name), d.Headline,
                L.T("Back up your files. The Disks page shows what is wrong."))
            {
                Action = IssueAction.DisksPage,
            });
        }

        var bad = Of(events, Disk, 7);
        if (bad.Count > 0)
        {
            var number = DiskNumber(bad);
            issues.Add(new DiagnosticIssue("disk-bad-blocks", IssueSeverity.Problem,
                number is { } n ? L.F("Disk {0} has damaged areas", n) : L.T("A disk has damaged areas"), Seen(bad, days),
                L.T("Back up your files now and check the disk health on the Disks page."))
            {
                Count = bad.Count,
                LastSeen = Last(bad),
                Action = IssueAction.DisksPage,
            });
        }

        var io = events.Where(e => (e.Provider == Disk && e.Id is 11 or 51 or 153)
            || (e.Id == 129 && (e.Provider.StartsWith("stor", StringComparison.OrdinalIgnoreCase) || e.Provider.StartsWith("iaStor", StringComparison.OrdinalIgnoreCase)))).ToList();
        if (io.Count > 0)
        {
            var number = DiskNumber(io);
            issues.Add(new DiagnosticIssue("disk-io", io.Count >= 10 ? IssueSeverity.Problem : IssueSeverity.Attention,
                number is { } n ? L.F("Disk {0} is having trouble reading or writing", n) : L.T("A disk is having trouble reading or writing"), Seen(io, days),
                L.T("Often a loose or faulty cable, or a disk that is starting to fail. Back up your files and check the disk on the Disks page."))
            {
                Count = io.Count,
                LastSeen = Last(io),
                Action = IssueAction.DisksPage,
            });
        }

        var ntfs = events.Where(e => e.Id == 55 && e.Provider is "Ntfs" or "Microsoft-Windows-Ntfs").ToList();
        if (ntfs.Count > 0)
        {
            var drive = ntfs.SelectMany(e => e.Data).FirstOrDefault(a => DriveLetter().IsMatch(a));
            issues.Add(new DiagnosticIssue("ntfs", IssueSeverity.Problem,
                drive is null ? L.T("The file system has errors") : L.F("The file system on {0} has errors", drive), Seen(ntfs, days),
                L.T("Use “Check for errors” on the Optimize page. Back up your files first."))
            {
                Count = ntfs.Count,
                LastSeen = Last(ntfs),
                Action = IssueAction.OptimizePage,
            });
        }
    }

    private static void Programs(IReadOnlyList<EventRecord> events, int days, List<DiagnosticIssue> issues)
    {
        var apps = events.Where(e => (e.Provider == AppError && e.Id == 1000) || (e.Provider == AppHang && e.Id == 1002))
            .Where(e => e.Arg(0).Length > 0)
            .GroupBy(e => e.Arg(0), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= RepeatThreshold)
            .OrderByDescending(g => g.Count())
            .Take(MaxPrograms);
        foreach (var g in apps)
        {
            var list = g.ToList();
            var freezes = list.All(e => e.Provider == AppHang);
            issues.Add(new DiagnosticIssue("app:" + g.Key.ToLowerInvariant(), list.Count >= 10 ? IssueSeverity.Attention : IssueSeverity.Info,
                freezes ? L.F("{0} keeps freezing", g.Key) : L.F("{0} keeps crashing", g.Key), Seen(list, days),
                L.T("Update or reinstall the program. If it started after an update or a new add-on, that is the likely cause."))
            {
                Count = list.Count,
                LastSeen = Last(list),
                Action = IssueAction.ReliabilityMonitor,
            });
        }

        var services = Of(events, ServiceControl, 7031).Concat(Of(events, ServiceControl, 7034))
            .Where(e => e.Arg(0).Length > 0)
            .GroupBy(e => e.Arg(0), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= RepeatThreshold)
            .OrderByDescending(g => g.Count())
            .Take(MaxServices);
        foreach (var g in services)
        {
            var list = g.ToList();
            issues.Add(new DiagnosticIssue("service:" + g.Key.ToLowerInvariant(), IssueSeverity.Info, L.F("The “{0}” service keeps stopping", g.Key), Seen(list, days),
                L.T("Windows usually restarts it on its own. If it keeps happening, update or reinstall the program it belongs to."))
            {
                Count = list.Count,
                LastSeen = Last(list),
            });
        }
    }

    private static void Memory(IReadOnlyList<EventRecord> events, int days, List<DiagnosticIssue> issues)
    {
        var low = Of(events, LowMemory, 2004);
        if (low.Count == 0)
        {
            return;
        }
        // The event lists the three programs using the most memory; the first one starts at data index 20 with its
        // memory use (commit, bytes) three fields later.
        var top = low.Select(e => (Name: e.Arg(20), Bytes: long.TryParse(e.Arg(23), CultureInfo.InvariantCulture, out var b) ? b : 0))
            .Where(t => t.Name.Length > 0 && t.Bytes > 0)
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var detail = Seen(low, days);
        if (top is not null)
        {
            detail += " " + L.F("The program using the most memory was usually {0} (up to {1}).", top.Key, Bytes.Format(top.Max(t => t.Bytes)));
        }
        issues.Add(new DiagnosticIssue("low-memory", low.Count >= 10 ? IssueSeverity.Problem : IssueSeverity.Attention,
            L.T("Windows ran low on memory"), detail,
            L.T("Close what you are not using and see in Task Manager what takes the most memory. If it happens often, the PC needs more RAM or a larger page file."))
        {
            Count = low.Count,
            LastSeen = Last(low),
            Action = IssueAction.TaskManager,
        });
    }

    internal static DiagnosticIssue? Device(DeviceProblem d)
    {
        // 22 = disabled on purpose, 45 = not plugged in right now: neither is a fault.
        if (d.Code is 0 or 22 or 45)
        {
            return null;
        }
        var name = d.Name.Length > 0 ? d.Name : d.Class.Length > 0 ? d.Class : L.T("A device");
        var why = d.Code switch
        {
            1 => L.T("It is not configured correctly (code 1)."),
            3 => L.T("Its driver may be damaged, or the PC is low on memory (code 3)."),
            10 => L.T("Windows could not start it (code 10)."),
            12 => L.T("It cannot find enough free resources (code 12)."),
            14 => L.T("It needs a restart to work (code 14)."),
            18 => L.T("Its driver needs to be reinstalled (code 18)."),
            19 => L.T("Its settings in the registry are damaged (code 19)."),
            24 => L.T("It is not present or not working properly (code 24)."),
            28 => L.T("Its driver is not installed (code 28)."),
            31 => L.T("Windows could not load its driver (code 31)."),
            39 => L.T("Its driver is missing or damaged (code 39)."),
            43 => L.T("Windows stopped it because it reported problems (code 43)."),
            52 => L.T("Its driver has no valid digital signature (code 52)."),
            _ => L.F("Windows reports problem code {0}.", d.Code),
        };
        return new DiagnosticIssue("device:" + name.ToLowerInvariant(), d.Code == 14 ? IssueSeverity.Info : IssueSeverity.Attention,
            L.F("{0} is not working", name), why,
            d.Code == 14 ? L.T("Restart the PC.")
                : L.T("Update its driver through Windows Update or the maker's website, or uninstall it in Device Manager and restart."))
        {
            Action = d.Code == 14 ? IssueAction.None : IssueAction.DeviceManager,
        };
    }

    internal static DiagnosticIssue? Battery(BatteryCapacity? b)
    {
        if (b is null || b.Designed <= 0 || b.FullCharge <= 0)
        {
            return null;
        }
        var holds = (int)Math.Round(Math.Min(100, 100.0 * b.FullCharge / b.Designed));
        if (holds > 75)
        {
            return null;
        }
        return new DiagnosticIssue("battery", holds <= 50 ? IssueSeverity.Problem : IssueSeverity.Attention,
            L.F("The battery holds {0}% of its original charge", holds),
            L.F("Built for {0:N0} mWh, it now holds {1:N0} mWh when full.", b.Designed, b.FullCharge),
            L.T("Batteries wear out with use. If the PC no longer lasts long enough unplugged, replace the battery."));
    }

    private static IEnumerable<DiagnosticIssue> SystemState(SystemFacts s)
    {
        if (s.SystemSize > 0)
        {
            var free = (double)s.SystemFree / s.SystemSize;
            if (free < 0.05 || s.SystemFree < 3L << 30)
            {
                yield return Full(IssueSeverity.Problem);
            }
            else if (free < 0.10 || s.SystemFree < 10L << 30)
            {
                yield return Full(IssueSeverity.Attention);
            }
        }
        var daysUp = (int)s.Uptime.TotalDays;
        if (daysUp >= 14)
        {
            yield return new DiagnosticIssue("uptime", IssueSeverity.Info, L.F("The PC has not restarted in {0} days", daysUp),
                L.T("Shutting down does not count when fast startup is on; only a restart does."),
                L.T("Restart once in a while so Windows can finish updates and free memory."));
        }

        DiagnosticIssue Full(IssueSeverity severity) => new("system-space", severity, L.F("Disk {0} is almost full", s.SystemDrive),
            L.F("{0} free of {1}.", Bytes.Format(s.SystemFree), Bytes.Format(s.SystemSize)),
            L.T("Windows gets slow and updates fail when the system disk is full. The Cleanup page shows what can go."))
        {
            Action = IssueAction.CleanupPage,
        };
    }

    private static List<EventRecord> Of(IReadOnlyList<EventRecord> events, string provider, int id) =>
        [.. events.Where(e => e.Id == id && e.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase))];

    private static DateTime Last(IEnumerable<EventRecord> events) => events.Max(e => e.TimeUtc).ToLocalTime();

    /// <summary>"3 times in the last 30 days, the last one on 11/3/2026."</summary>
    private static string Seen(IReadOnlyCollection<EventRecord> events, int days)
    {
        var last = Last(events);
        return events.Count == 1
            ? L.F("Once in the last {0} days, on {1:d}.", days, last)
            : L.F("{0} times in the last {1} days, the last one on {2:d}.", events.Count, days, last);
    }

    /// <summary>Stop code from a blue screen report ("0x0000009f (...)") or from Kernel-Power 41 (decimal).</summary>
    internal static uint? StopCode(string text, bool decimalText)
    {
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var hex = new string([.. text[2..].TakeWhile(Uri.IsHexDigit)]);
            return uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : null;
        }
        return decimalText && uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    internal static string StopCodeName(uint code) =>
        StopCodes.TryGetValue(code, out var name) ? $"{name} (0x{code:X})" : $"0x{code:X}";

    private static int? DiskNumber(IEnumerable<EventRecord> events) =>
        events.SelectMany(e => e.Data).Select(a => HarddiskNumber().Match(a)).Where(m => m.Success)
            .Select(m => (int?)int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).FirstOrDefault();

    [GeneratedRegex(@"Harddisk(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex HarddiskNumber();

    [GeneratedRegex(@"^[A-Za-z]:$")]
    private static partial Regex DriveLetter();
}
