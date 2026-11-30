using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

public enum DiskKind
{
    Unknown,
    Ssd,
    Hdd,
}

public enum HealthLevel
{
    Unknown,
    Good,
    Attention,
    Critical,
}

/// <summary>A volume with a drive letter (C:, D:...) and the physical disk it lives on.</summary>
public sealed record VolumeInfo(int Disk, char Letter, string Label, string FileSystem, long Size, long Free, string Health)
{
    public long Used => Math.Max(0, Size - Free);

    public double UsedFraction => Size > 0 ? (double)Used / Size : 0;

    public string Name => Label.Length > 0 ? $"{Letter}: ({Label})" : $"{Letter}:";
}

/// <summary>What Windows knows about the physical disk (Get-PhysicalDisk + reliability counters).</summary>
public sealed record PhysicalDiskInfo
{
    public int Number { get; init; }

    public string Model { get; init; } = "";

    public string Serial { get; init; } = "";

    public DiskKind Kind { get; init; }

    /// <summary>NVMe, SATA, USB, RAID...</summary>
    public string Bus { get; init; } = "";

    public long Size { get; init; }

    public string Firmware { get; init; } = "";

    /// <summary>Healthy, Warning, Unhealthy (from Windows).</summary>
    public string WindowsHealth { get; init; } = "";

    public string OperationalStatus { get; init; } = "";

    public int? Temperature { get; init; }

    public int? Wear { get; init; }

    public long? PowerOnHours { get; init; }

    public long? ReadErrors { get; init; }

    public long? WriteErrors { get; init; }

    public IReadOnlyList<VolumeInfo> Volumes { get; init; } = [];

    public string KindText => Kind switch
    {
        DiskKind.Ssd when Bus.Equals("NVMe", StringComparison.OrdinalIgnoreCase) => "SSD NVMe",
        DiskKind.Ssd => Bus.Length > 0 ? $"SSD {Bus}" : "SSD",
        DiskKind.Hdd => Bus.Length > 0 ? L.F("HDD {0}", Bus) : L.T("HDD"),
        _ => Bus.Length > 0 ? L.F("Disk {0}", Bus) : L.T("Disk"),
    };
}

/// <summary>S.M.A.R.T. reading (smartctl). Null fields: the disk does not report them.</summary>
public sealed record SmartData
{
    public string Model { get; init; } = "";

    public string Serial { get; init; } = "";

    public string Firmware { get; init; } = "";

    public string Protocol { get; init; } = "";

    /// <summary>Result of the disk's own self-test. False = the disk says it is failing.</summary>
    public bool? Passed { get; init; }

    public int? Temperature { get; init; }

    /// <summary>How much of the rated life has been used (can exceed 100).</summary>
    public int? PercentUsed { get; init; }

    public int? AvailableSpare { get; init; }

    public int? SpareThreshold { get; init; }

    public int CriticalWarning { get; init; }

    public long? PowerOnHours { get; init; }

    public long? PowerCycles { get; init; }

    public long? UnsafeShutdowns { get; init; }

    public long? MediaErrors { get; init; }

    public long? BytesWritten { get; init; }

    public long? BytesRead { get; init; }

    public long? Reallocated { get; init; }

    public long? Pending { get; init; }

    public long? Uncorrectable { get; init; }

    public long? CrcErrors { get; init; }

    public long? WarningTempMinutes { get; init; }

    /// <summary>0 = SSD; HDD rotation in rpm; null = not reported.</summary>
    public int? RotationRate { get; init; }
}

public sealed record HealthNote(HealthLevel Level, string Text);

public sealed record HealthReport(HealthLevel Level, string Headline, IReadOnlyList<HealthNote> Notes)
{
    public int? LifeLeftPercent { get; init; }

    /// <summary>Estimate in years assuming the same usage rate; null when it cannot be estimated.</summary>
    public double? YearsLeft { get; init; }
}

/// <summary>A full disk for the screen: Windows + S.M.A.R.T. + assessment + vendor app.</summary>
public sealed record DiskStatus(PhysicalDiskInfo Disk, SmartData? Smart, HealthReport Health, VendorTool? Tool);
