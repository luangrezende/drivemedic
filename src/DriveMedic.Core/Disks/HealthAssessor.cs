using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

/// <summary>Turns the disk numbers into a plain-language verdict, with the reason for each warning.
/// Thresholds follow what the vendors themselves use (rated life, spare blocks, reallocated sectors, temperature).</summary>
public static class HealthAssessor
{
    /// <summary>Typical daily use, to convert power-on hours into years of estimate.</summary>
    public const double HoursPerDay = 8;

    public static HealthReport Assess(PhysicalDiskInfo disk, SmartData? smart)
    {
        var notes = new List<HealthNote>();
        var isSsd = disk.Kind == DiskKind.Ssd || smart?.RotationRate == 0;

        switch (disk.WindowsHealth)
        {
            case "Unhealthy":
                notes.Add(new(HealthLevel.Critical, L.T("Windows flagged this disk as faulty.")));
                break;
            case "Warning":
                notes.Add(new(HealthLevel.Attention, L.T("Windows raised a warning for this disk.")));
                break;
        }

        if (smart?.Passed == false)
        {
            notes.Add(new(HealthLevel.Critical, L.T("The disk's own self-test says it is failing.")));
        }
        if (smart is { CriticalWarning: not 0 } s)
        {
            notes.AddRange(CriticalWarnings(s.CriticalWarning));
        }

        var used = smart?.PercentUsed ?? disk.Wear;
        int? lifeLeft = used is { } u ? Math.Clamp(100 - u, 0, 100) : null;
        if (used is { } pu)
        {
            // Exhausted rated life is a write estimate, not a defect: on its own it is only attention. It becomes critical
            // through the real failure signs (self-test, critical warning, spare, sectors) assessed below.
            if (pu >= 100)
            {
                notes.Add(new(HealthLevel.Attention, L.F("It has written its whole rated life ({0}% used). Without errors it usually keeps working, but keep your backups current and plan to replace it.", pu)));
            }
            else if (pu >= 90)
            {
                notes.Add(new(HealthLevel.Attention, L.F("Close to the end of its rated life ({0}% used). Plan to replace it.", pu)));
            }
        }

        if (smart is { AvailableSpare: { } spare, SpareThreshold: { } threshold })
        {
            if (spare <= threshold)
            {
                notes.Add(new(HealthLevel.Critical, L.F("The spare block reserve is used up ({0}%, limit {1}%).", spare, threshold)));
            }
            else if (spare <= threshold + 10)
            {
                notes.Add(new(HealthLevel.Attention, L.F("The spare block reserve is low ({0}%).", spare)));
            }
        }

        if (smart?.MediaErrors is > 0 and var media)
        {
            notes.Add(new(HealthLevel.Attention, L.F("{0:N0} data read error(s) recorded. Back up what matters.", media)));
        }
        if (smart?.Reallocated is > 0 and var realloc)
        {
            notes.Add(new(realloc > 100 ? HealthLevel.Critical : HealthLevel.Attention,
                L.F("{0:N0} bad sector(s) already swapped for spares. If the number grows, replace the disk.", realloc)));
        }
        if (smart?.Pending is > 0 and var pending)
        {
            notes.Add(new(pending > 10 ? HealthLevel.Critical : HealthLevel.Attention,
                L.F("{0:N0} unstable sector(s) waiting to be swapped.", pending)));
        }
        if (smart?.Uncorrectable is > 0 and var unc)
        {
            notes.Add(new(HealthLevel.Attention, L.F("{0:N0} sector(s) could not be read. Back up your data.", unc)));
        }
        if (smart?.CrcErrors is > 0 and var crc)
        {
            notes.Add(new(HealthLevel.Attention, L.F("{0:N0} communication error(s): usually a bad or loose SATA cable, not the disk.", crc)));
        }
        if ((disk.ReadErrors ?? 0) + (disk.WriteErrors ?? 0) is > 0 and var winErrors && smart is null)
        {
            notes.Add(new(HealthLevel.Attention, L.F("{0:N0} uncorrected read or write error(s).", winErrors)));
        }

        var temp = smart?.Temperature ?? disk.Temperature;
        if (temp is { } t)
        {
            var (warn, crit) = isSsd ? (70, 80) : (50, 60);
            if (t >= crit)
            {
                notes.Add(new(HealthLevel.Critical, L.F("Very hot right now ({0} °C). Improve ventilation; heat shortens the disk's life.", t)));
            }
            else if (t >= warn)
            {
                notes.Add(new(HealthLevel.Attention, L.F("Hot ({0} °C). Ideally it stays below {1} °C.", t, warn)));
            }
        }

        double? years = null;
        if (used is > 0 and < 100 && smart?.PowerOnHours is > 0 and var hours)
        {
            var hoursLeft = hours * (100.0 - used.Value) / used.Value;
            years = hoursLeft / (HoursPerDay * 365);
        }

        var level = notes.Count > 0 ? notes.Max(n => n.Level)
            : smart is not null || disk.WindowsHealth == "Healthy" ? HealthLevel.Good
            : HealthLevel.Unknown;
        var headline = level switch
        {
            HealthLevel.Critical => L.T("At risk: back up now"),
            HealthLevel.Attention => L.T("Needs attention"),
            HealthLevel.Good => L.T("Healthy"),
            _ => L.T("No health data"),
        };
        return new HealthReport(level, headline, notes) { LifeLeftPercent = lifeLeft, YearsLeft = years };
    }

    private static IEnumerable<HealthNote> CriticalWarnings(int bits)
    {
        if ((bits & 0x01) != 0)
        {
            yield return new(HealthLevel.Critical, L.T("The SSD warned: its spare block reserve is below the minimum."));
        }
        if ((bits & 0x02) != 0)
        {
            yield return new(HealthLevel.Attention, L.T("The SSD warned: temperature is out of range."));
        }
        if ((bits & 0x04) != 0)
        {
            yield return new(HealthLevel.Critical, L.T("The SSD warned: reliability dropped because of internal errors."));
        }
        if ((bits & 0x08) != 0)
        {
            yield return new(HealthLevel.Critical, L.T("The SSD went read-only to protect your data. Copy everything now."));
        }
        if ((bits & 0x10) != 0)
        {
            yield return new(HealthLevel.Attention, L.T("The SSD warned: its power-loss protection failed."));
        }
    }
}
