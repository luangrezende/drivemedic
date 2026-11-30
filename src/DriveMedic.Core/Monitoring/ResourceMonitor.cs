namespace DriveMedic.Core.Monitoring;

/// <summary>Reads the PC step by step, finds spikes and saves them to the log. The caller sets the pace.</summary>
public sealed class ResourceMonitor(ISystemProbe probe, SpikeLog log)
{
    private readonly SpikeDetector detector = new();
    private RawSnapshot? previous;

    /// <summary>Takes a reading. The first call returns no sample: rates need two readings.</summary>
    public (SystemSample? Sample, IReadOnlyList<Spike> Ended) Step()
    {
        var now = probe.Take();
        var before = previous;
        previous = now;
        if (before is null)
        {
            return (null, []);
        }
        var sample = UsageCalculator.Compute(before, now, Environment.ProcessorCount);
        return (sample, Save(detector.Add(sample)));
    }

    /// <summary>Ends and saves the spikes still going.</summary>
    public IReadOnlyList<Spike> Stop() => Save(detector.Flush());

    private IReadOnlyList<Spike> Save(IReadOnlyList<Spike> spikes)
    {
        foreach (var spike in spikes)
        {
            log.Append(spike);
        }
        return spikes;
    }
}
