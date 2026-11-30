namespace DriveMedic.Core.Monitoring;

public enum Resource
{
    Cpu,
    Memory,
    Disk,
}

/// <summary>Counters of one process at one moment. Times are in 100 ns ticks; <paramref name="StartTicks"/> tells a
/// process apart from a later one that got the same id.</summary>
public sealed record RawProcess(int Pid, string Name, long StartTicks, long CpuTicks, long IoBytes, long MemoryBytes);

/// <summary>Raw counters of the PC at one moment. Rates come from two of these (<see cref="UsageCalculator"/>).
/// <paramref name="DiskBusy"/> is the busiest disk's active time since the previous reading, or null when Windows
/// does not report it.</summary>
public sealed record RawSnapshot(DateTime Time, long IdleTicks, long KernelTicks, long UserTicks, long MemoryTotal, long MemoryAvailable,
    double? DiskBusy, IReadOnlyList<RawProcess> Processes);

/// <summary>What the programs with one name used between two readings (all their processes together).</summary>
public sealed record ProcessUsage(string Name, int Count, double Cpu, long MemoryBytes, long DiskBytesPerSecond);

/// <summary>Usage of the PC between two readings, in percent.</summary>
public sealed record SystemSample(DateTime Time, double Cpu, double Memory, double? Disk, long MemoryUsed, long MemoryTotal,
    IReadOnlyList<ProcessUsage> Processes)
{
    public double? Value(Resource resource) => resource switch
    {
        Resource.Cpu => Cpu,
        Resource.Memory => Memory,
        _ => Disk,
    };
}

/// <summary>A resource that stayed high. <paramref name="CulpritValue"/> is the culprit's average processor percent,
/// its largest memory in bytes, or its average disk bytes per second, by <paramref name="Resource"/>.</summary>
public sealed record Spike(Resource Resource, DateTime Start, DateTime End, double Peak, string? Culprit, double CulpritValue)
{
    public TimeSpan Duration => End - Start;
}

/// <summary>Reads the raw counters of this PC.</summary>
public interface ISystemProbe : IDisposable
{
    RawSnapshot Take();
}
