using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Monitoring;

/// <summary>How a spike reads, in the current language (shared by the app and the CLI).</summary>
public static class SpikeText
{
    public static string Title(Spike spike)
    {
        var peak = (int)Math.Round(spike.Peak);
        var length = Duration(spike.Duration);
        return spike.Resource switch
        {
            Resource.Cpu => L.F("Processor at {0}% for {1}", peak, length),
            Resource.Memory => L.F("Memory at {0}% for {1}", peak, length),
            _ => L.F("Disk at {0}% for {1}", peak, length),
        };
    }

    public static string Culprit(Spike spike) => spike.Culprit is not { } name
        ? L.T("No single program stood out.")
        : spike.Resource switch
        {
            Resource.Cpu => L.F("Mostly {0} ({1}% of the processor on average).", name, (int)Math.Round(spike.CulpritValue)),
            Resource.Memory => L.F("Mostly {0} (up to {1} of memory).", name, Bytes.Format((long)spike.CulpritValue)),
            _ => L.F("Mostly {0} ({1}/s on average).", name, Bytes.Format((long)spike.CulpritValue)),
        };

    public static string Duration(TimeSpan span) => span.TotalMinutes < 1
        ? L.F("{0} s", (int)Math.Round(span.TotalSeconds))
        : span.TotalHours < 1
            ? L.F("{0} min", (int)Math.Round(span.TotalMinutes))
            : L.F("{0} h {1} min", (int)span.TotalHours, span.Minutes);
}
