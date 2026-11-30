using DriveMedic.Core.Monitoring;

namespace DriveMedic.Tests;

public sealed class UsageCalculatorTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static RawSnapshot At(double seconds, long idle, long busy, params RawProcess[] processes) =>
        new(T0.AddSeconds(seconds), idle, idle + busy, 0, 16L << 30, 4L << 30, null, processes);

    [Fact]
    public void Processor_use_is_the_share_of_time_that_was_not_idle()
    {
        var sample = UsageCalculator.Compute(At(0, 0, 0), At(1, 30, 70), cores: 1);

        Assert.Equal(70, sample.Cpu, precision: 3);
        Assert.Equal(75, sample.Memory, precision: 3);
    }

    [Fact]
    public void Processes_with_the_same_name_are_added_together()
    {
        var oneSecond = TimeSpan.TicksPerSecond;
        var sample = UsageCalculator.Compute(
            At(0, 0, 0, new RawProcess(1, "chrome", 5, 0, 0, 100), new RawProcess(2, "chrome", 6, 0, 0, 200)),
            At(1, 0, 0, new RawProcess(1, "chrome", 5, oneSecond / 4, 1000, 100), new RawProcess(2, "chrome", 6, oneSecond / 4, 3000, 200)),
            cores: 1);

        var chrome = Assert.Single(sample.Processes);
        Assert.Equal(2, chrome.Count);
        Assert.Equal(50, chrome.Cpu, precision: 3);
        Assert.Equal(300, chrome.MemoryBytes);
        Assert.Equal(4000, chrome.DiskBytesPerSecond);
    }

    [Fact]
    public void A_new_process_that_reuses_an_id_starts_from_zero()
    {
        var sample = UsageCalculator.Compute(
            At(0, 0, 0, new RawProcess(7, "old", 1, 100, 50, 1)),
            At(1, 0, 0, new RawProcess(7, "new", 2, 5_000_000, 9_000, 1)),
            cores: 1);

        Assert.Equal(0, Assert.Single(sample.Processes).Cpu);
    }
}

public sealed class SpikeDetectorTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static SystemSample Cpu(int second, double cpu, params ProcessUsage[] processes) =>
        new(T0.AddSeconds(second), cpu, 40, 5, 0, 0, processes);

    private static IReadOnlyList<Spike> Feed(SpikeDetector detector, params SystemSample[] samples) =>
        [.. samples.SelectMany(detector.Add)];

    [Fact]
    public void A_processor_held_high_for_15_seconds_is_a_spike_with_the_program_behind_it()
    {
        var detector = new SpikeDetector();
        var game = new ProcessUsage("game", 1, 80, 0, 0);
        var browser = new ProcessUsage("browser", 3, 10, 0, 0);

        var spikes = Feed(detector, [.. Enumerable.Range(0, 16).Select(s => Cpu(s, 95, game, browser)), Cpu(16, 20)]);

        var spike = Assert.Single(spikes);
        Assert.Equal(Resource.Cpu, spike.Resource);
        Assert.Equal(TimeSpan.FromSeconds(15), spike.Duration);
        Assert.Equal("game", spike.Culprit);
        Assert.Equal(80, spike.CulpritValue, precision: 3);
    }

    [Fact]
    public void A_short_burst_is_not_a_spike()
    {
        var spikes = Feed(new SpikeDetector(), [.. Enumerable.Range(0, 10).Select(s => Cpu(s, 100)), Cpu(10, 10)]);

        Assert.Empty(spikes);
    }

    [Fact]
    public void A_dip_that_stays_above_the_end_limit_does_not_split_the_spike()
    {
        var spikes = Feed(new SpikeDetector(),
            [.. Enumerable.Range(0, 10).Select(s => Cpu(s, 95)), Cpu(10, 80), .. Enumerable.Range(11, 10).Select(s => Cpu(s, 95)), Cpu(21, 10)]);

        Assert.Equal(TimeSpan.FromSeconds(20), Assert.Single(spikes).Duration);
    }

    [Fact]
    public void For_memory_the_culprit_is_the_program_that_used_the_most()
    {
        var detector = new SpikeDetector();
        SystemSample Memory(int s, double percent, long bigMemory) =>
            new(T0.AddSeconds(s), 10, percent, 5, 0, 0, [new ProcessUsage("big", 1, 0, bigMemory, 0), new ProcessUsage("small", 1, 0, 1 << 20, 0)]);

        var spikes = Feed(detector, [.. Enumerable.Range(0, 16).Select(s => Memory(s, 93, s == 5 ? 6L << 30 : 2L << 30)), Memory(16, 60, 0)]);

        var spike = Assert.Single(spikes);
        Assert.Equal("big", spike.Culprit);
        Assert.Equal(6L << 30, spike.CulpritValue);
    }

    [Fact]
    public void Stopping_ends_a_spike_that_is_still_going()
    {
        var detector = new SpikeDetector();
        Feed(detector, [.. Enumerable.Range(0, 20).Select(s => Cpu(s, 99))]);

        Assert.Equal(TimeSpan.FromSeconds(19), Assert.Single(detector.Flush()).Duration);
    }
}

public sealed class SpikeLogTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private readonly string dir = Directory.CreateTempSubdirectory("dm-spikes-").FullName;

    private string LogPath => Path.Combine(dir, "spikes.jsonl");

    private static Spike At(int minute) => new(Resource.Disk, T0.AddMinutes(minute), T0.AddMinutes(minute + 1), 100, "backup", 50_000_000);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Fact]
    public void Recent_spikes_come_newest_first()
    {
        var log = new SpikeLog(LogPath);
        log.Append(At(1));
        log.Append(At(5));
        log.Append(At(3));

        Assert.Equal([At(5), At(3), At(1)], log.Recent());
    }

    [Fact]
    public void A_damaged_line_is_skipped()
    {
        var log = new SpikeLog(LogPath);
        log.Append(At(1));
        File.AppendAllText(LogPath, "{not json\n");
        log.Append(At(2));

        Assert.Equal(2, log.Recent().Count);
    }

    [Fact]
    public void Only_the_newest_spikes_are_kept()
    {
        var log = new SpikeLog(LogPath);
        File.WriteAllLines(LogPath, Enumerable.Range(0, 5000).Select(_ => System.Text.Json.JsonSerializer.Serialize(At(0)) + new string(' ', 100)));

        log.Append(At(9));

        Assert.Equal(SpikeLog.Keep, File.ReadLines(LogPath).Count());
        Assert.Equal(At(9), log.Recent()[0]);
    }
}

public sealed class ResourceMonitorTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("dm-monitor-").FullName;

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private sealed class FakeProbe(params RawSnapshot[] snapshots) : ISystemProbe
    {
        private int next;

        public RawSnapshot Take() => snapshots[Math.Min(next++, snapshots.Length - 1)];

        public void Dispose()
        {
        }
    }

    [Fact]
    public void The_first_reading_has_no_sample_because_rates_need_two()
    {
        var t0 = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        var probe = new FakeProbe(
            new RawSnapshot(t0, 0, 0, 0, 100, 50, null, []),
            new RawSnapshot(t0.AddSeconds(1), 50, 100, 0, 100, 50, null, []));
        var monitor = new ResourceMonitor(probe, new SpikeLog(Path.Combine(dir, "spikes.jsonl")));

        Assert.Null(monitor.Step().Sample);
        Assert.Equal(50, monitor.Step().Sample!.Cpu, precision: 3);
    }

    [Fact]
    public void Spikes_still_going_when_monitoring_stops_are_saved()
    {
        var t0 = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        var snapshots = Enumerable.Range(0, 20).Select(s => new RawSnapshot(t0.AddSeconds(s), 0, s * 100L, 0, 100, 50, null, [])).ToArray();
        var log = new SpikeLog(Path.Combine(dir, "spikes.jsonl"));
        var monitor = new ResourceMonitor(new FakeProbe(snapshots), log);

        for (var i = 0; i < 20; i++)
        {
            monitor.Step();
        }
        monitor.Stop();

        Assert.Equal(Resource.Cpu, Assert.Single(log.Recent()).Resource);
    }
}
