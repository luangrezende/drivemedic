namespace DriveMedic.Core.Monitoring;

/// <summary>Finds spikes: a resource at <see cref="StartAt"/>% or more that stays above <see cref="EndBelow"/>% for at
/// least <see cref="MinDuration"/>. The gap between the two limits keeps one long spike from being split in many.</summary>
public sealed class SpikeDetector
{
    public const double StartAt = 90;
    public const double EndBelow = 75;
    public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(15);

    private static readonly Resource[] Resources = [Resource.Cpu, Resource.Memory, Resource.Disk];
    private readonly Dictionary<Resource, Open> open = [];

    /// <summary>Adds a sample; returns the spikes that ended with it.</summary>
    public IReadOnlyList<Spike> Add(SystemSample sample)
    {
        var ended = new List<Spike>();
        foreach (var resource in Resources)
        {
            if (sample.Value(resource) is not { } value)
            {
                continue;
            }
            if (open.TryGetValue(resource, out var spike))
            {
                if (value < EndBelow)
                {
                    open.Remove(resource);
                    if (spike.Finish(resource) is { } done)
                    {
                        ended.Add(done);
                    }
                }
                else
                {
                    spike.Track(resource, sample, value);
                }
            }
            else if (value >= StartAt)
            {
                var started = new Open(sample.Time);
                started.Track(resource, sample, value);
                open[resource] = started;
            }
        }
        return ended;
    }

    /// <summary>Ends the spikes still going (when monitoring stops); returns the ones long enough to count.</summary>
    public IReadOnlyList<Spike> Flush()
    {
        var ended = open.Select(o => o.Value.Finish(o.Key)).OfType<Spike>().ToList();
        open.Clear();
        return ended;
    }

    private sealed class Open(DateTime start)
    {
        private readonly Dictionary<string, double> weight = new(StringComparer.OrdinalIgnoreCase);
        private readonly DateTime first = start;
        private DateTime last = start;
        private double peak;
        private int samples;

        public void Track(Resource resource, SystemSample sample, double value)
        {
            last = sample.Time;
            peak = Math.Max(peak, value);
            samples++;
            foreach (var p in sample.Processes)
            {
                var w = resource switch
                {
                    Resource.Cpu => p.Cpu,
                    Resource.Memory => p.MemoryBytes,
                    _ => p.DiskBytesPerSecond,
                };
                // Memory: the largest a program got; processor and disk: summed, averaged at the end.
                weight[p.Name] = resource == Resource.Memory ? Math.Max(weight.GetValueOrDefault(p.Name), w) : weight.GetValueOrDefault(p.Name) + w;
            }
        }

        public Spike? Finish(Resource resource)
        {
            if (last - first < MinDuration)
            {
                return null;
            }
            var top = weight.Where(w => w.Value > 0).OrderByDescending(w => w.Value).FirstOrDefault();
            var value = top.Key is null ? 0 : resource == Resource.Memory ? top.Value : top.Value / samples;
            return new Spike(resource, first, last, peak, top.Key, value);
        }
    }
}
