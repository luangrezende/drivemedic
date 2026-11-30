using DriveMedic.Core.Disks;

namespace DriveMedic.Core.Diagnostics;

public enum IssueSeverity
{
    Info,
    Attention,
    Problem,
}

/// <summary>What the button next to an issue does.</summary>
public enum IssueAction
{
    None,
    ReliabilityMonitor,
    DeviceManager,
    TaskManager,
    DisksPage,
    OptimizePage,
    CleanupPage,
}

/// <summary>One thing that is wrong, or worth a look, with what to do about it.</summary>
/// <param name="Key">Stable id (for example "bsod" or "app:chrome.exe").</param>
public sealed record DiagnosticIssue(string Key, IssueSeverity Severity, string Title, string Detail, string Advice)
{
    public int Count { get; init; } = 1;

    /// <summary>Local time of the most recent occurrence, when it comes from an event.</summary>
    public DateTime? LastSeen { get; init; }

    public IssueAction Action { get; init; }
}

public sealed record DiagnosticReport(IReadOnlyList<DiagnosticIssue> Issues, int Days)
{
    public int Problems => Issues.Count(i => i.Severity == IssueSeverity.Problem);

    public int Warnings => Issues.Count(i => i.Severity == IssueSeverity.Attention);

    public int Tips => Issues.Count(i => i.Severity == IssueSeverity.Info);

    /// <summary>Something could not be read (for example the event log); the report may be incomplete.</summary>
    public string? Note { get; init; }
}

/// <summary>An entry from the Windows event log: provider, event id, UTC time and the event data as text, in order.
/// The data is the same in every Windows language, unlike the message.</summary>
public sealed record EventRecord(string Provider, int Id, DateTime TimeUtc, IReadOnlyList<string> Data)
{
    public string Arg(int index) => index < Data.Count ? Data[index] : "";
}

/// <summary>A device that Windows flags with a problem code (Device Manager's yellow sign).</summary>
public sealed record DeviceProblem(string Name, string Class, int Code);

/// <summary>Battery capacity in mWh: what it was built for and what it holds now.</summary>
public sealed record BatteryCapacity(long Designed, long FullCharge);

public sealed record DiskHealthFact(string Name, HealthLevel Level, string Headline);

public sealed record SystemFacts(TimeSpan Uptime, string SystemDrive, long SystemFree, long SystemSize);

/// <summary>Everything the rules look at. Built from the PC by <see cref="DiagnosticsService"/>, or by hand in tests.</summary>
public sealed record DiagnosticInput(
    IReadOnlyList<EventRecord> Events,
    IReadOnlyList<DeviceProblem> Devices,
    BatteryCapacity? Battery,
    IReadOnlyList<DiskHealthFact> Disks,
    SystemFacts? System);
