using System.Globalization;
using DriveMedic.Core;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Monitoring;

/// <summary><c>dmedic monitor</c>: watches processor, memory and disk, prints the busiest program and records spikes;
/// <c>--history</c> lists the spikes recorded so far.</summary>
internal static class MonitorCommand
{
    public static async Task<int> RunAsync(Options options, AppPaths app, CancellationToken ct)
    {
        var log = new SpikeLog(SpikeLog.Default(app));
        if (options.Has("history"))
        {
            return History(log);
        }
        TimeSpan? limit = int.TryParse(options.Get("minutes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m > 0
            ? TimeSpan.FromMinutes(m)
            : null;
        Console.Error.WriteLine(L.F("Watching the PC. A resource above {0}% for {1} or more is recorded as a spike. Press Ctrl+C to stop.",
            SpikeDetector.StartAt, SpikeText.Duration(SpikeDetector.MinDuration)));

        using var probe = new WindowsProbe();
        var monitor = new ResourceMonitor(probe, log);
        var count = 0;
        var started = DateTime.UtcNow;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        monitor.Step();
        try
        {
            while (await timer.WaitForNextTickAsync(ct) && (limit is null || DateTime.UtcNow - started < limit))
            {
                var (sample, ended) = monitor.Step();
                if (sample is not null)
                {
                    Console.WriteLine(Line(sample));
                }
                count += Print(ended);
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C is how a watch ends.
        }
        count += Print(monitor.Stop());
        Console.WriteLine(L.F("Spikes recorded: {0}.", count));
        return 0;
    }

    private static string Line(SystemSample s)
    {
        var top = s.Processes.OrderByDescending(p => p.Cpu).FirstOrDefault();
        var disk = s.Disk is { } d ? $"{d,3:0}%" : "  --";
        return $"{s.Time.ToLocalTime():HH:mm:ss}  {L.T("Processor")} {s.Cpu,3:0}%  {L.T("Memory")} {s.Memory,3:0}%  {L.T("Disk")} {disk}"
            + (top is null ? "" : $"  {top.Name} {top.Cpu:0}%");
    }

    private static int Print(IReadOnlyList<Spike> spikes)
    {
        foreach (var spike in spikes)
        {
            Console.WriteLine($"  ! {SpikeText.Title(spike)}. {SpikeText.Culprit(spike)}");
        }
        return spikes.Count;
    }

    private static int History(SpikeLog log)
    {
        var spikes = log.Recent();
        if (spikes.Count == 0)
        {
            Console.WriteLine(L.T("No spikes recorded yet."));
            return 0;
        }
        foreach (var spike in spikes)
        {
            Console.WriteLine($"{spike.Start.ToLocalTime():yyyy-MM-dd HH:mm}  {SpikeText.Title(spike)}. {SpikeText.Culprit(spike)}");
        }
        return 0;
    }
}
