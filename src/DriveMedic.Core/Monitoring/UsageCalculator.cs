namespace DriveMedic.Core.Monitoring;

/// <summary>Turns two raw readings into usage percentages and per-program rates.</summary>
public static class UsageCalculator
{
    public static SystemSample Compute(RawSnapshot before, RawSnapshot now, int cores)
    {
        var total = now.KernelTicks - before.KernelTicks + (now.UserTicks - before.UserTicks);
        var idle = now.IdleTicks - before.IdleTicks;
        var cpu = total <= 0 ? 0 : Percent(total - idle, total);
        var used = now.MemoryTotal - now.MemoryAvailable;
        var memory = now.MemoryTotal <= 0 ? 0 : Percent(used, now.MemoryTotal);

        var seconds = (now.Time - before.Time).TotalSeconds;
        var wallTicks = seconds * TimeSpan.TicksPerSecond * Math.Max(1, cores);
        var previous = before.Processes.GroupBy(p => (p.Pid, p.StartTicks)).ToDictionary(g => g.Key, g => g.First());
        var processes = now.Processes
            .Select(p => previous.TryGetValue((p.Pid, p.StartTicks), out var b) && seconds > 0
                ? (p.Name, Cpu: Math.Max(0, p.CpuTicks - b.CpuTicks) * 100.0 / wallTicks, p.MemoryBytes, Io: Math.Max(0, p.IoBytes - b.IoBytes) / seconds)
                : (p.Name, Cpu: 0.0, p.MemoryBytes, Io: 0.0))
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ProcessUsage(g.First().Name, g.Count(), Math.Min(100, g.Sum(p => p.Cpu)), g.Sum(p => p.MemoryBytes), (long)g.Sum(p => p.Io)))
            .ToList();
        return new SystemSample(now.Time, cpu, memory, now.DiskBusy, used, now.MemoryTotal, processes);
    }

    private static double Percent(double part, double whole) => Math.Clamp(100.0 * part / whole, 0, 100);
}
