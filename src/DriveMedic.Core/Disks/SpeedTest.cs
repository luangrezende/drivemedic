using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

/// <summary>MB/s in decimal megabytes (like vendors and CrystalDiskMark).</summary>
public sealed record SpeedResult(double SeqReadMBps, double SeqWriteMBps, double RandomReadMBps, double RandomWriteMBps,
    double RandomReadIops, double RandomWriteIops);

public sealed record SpeedOptions(long FileBytes, TimeSpan RandomDuration)
{
    public static SpeedOptions Default { get; } = new(1L << 30, TimeSpan.FromSeconds(4));
}

public sealed record SpeedVerdict(bool Slow, string Text);

/// <summary>Speed test with a temporary file on the volume itself, bypassing the Windows cache
/// (FILE_FLAG_NO_BUFFERING): sequential in 1 MiB blocks and random in 4 KiB, one request at a time.
/// The file is deleted on close, even if the test is cancelled.</summary>
public static class SpeedTest
{
    public const string FilePrefix = "drivemedic-speed-";

    private const FileOptions NoBuffering = (FileOptions)0x20000000;
    private const int Alignment = 4096;
    private const int SeqBlock = 1 << 20;
    private const int RandomBlock = 4096;
    private const long SpareBytes = 2L << 30;

    /// <summary>On the Windows disk it uses the temp folder (the root needs administrator); on others, the volume root.</summary>
    public static string FolderFor(char letter, string systemDrive, string tempPath) =>
        char.ToUpperInvariant(letter) == char.ToUpperInvariant(systemDrive[0]) ? tempPath : $"{char.ToUpperInvariant(letter)}:\\";

    public static Task<SpeedResult> RunAsync(string folder, SpeedOptions options, IProgress<string>? progress, CancellationToken ct) =>
        Task.Run(() => Run(folder, options, progress, ct), ct);

    private static SpeedResult Run(string folder, SpeedOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var size = Math.Max(SeqBlock, options.FileBytes / SeqBlock * SeqBlock);
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;
        if (free < size + SpareBytes)
        {
            throw new InvalidOperationException(L.F("Not enough free space: the test needs {0} free.", Bytes.Format(size + SpareBytes)));
        }

        var buffer = GC.AllocateUninitializedArray<byte>(SeqBlock + Alignment, pinned: true);
        var start = (int)((Alignment - Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0).ToInt64() % Alignment) % Alignment);
        var block = buffer.AsMemory(start, SeqBlock);
        // Random data so compressing controllers do not inflate the result.
        Random.Shared.NextBytes(block.Span);

        var path = Path.Combine(folder, FilePrefix + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        using var handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            NoBuffering | FileOptions.DeleteOnClose, preallocationSize: size);

        progress?.Report(L.T("Writing sequentially..."));
        var seqWrite = Sequential(handle, block, size, write: true, ct);
        progress?.Report(L.T("Reading sequentially..."));
        var seqRead = Sequential(handle, block, size, write: false, ct);
        var small = block[..RandomBlock];
        progress?.Report(L.T("Reading small scattered blocks..."));
        var (randReadBytes, randReadOps, randReadTime) = Random4K(handle, small, size, write: false, options.RandomDuration, ct);
        progress?.Report(L.T("Writing small scattered blocks..."));
        var (randWriteBytes, randWriteOps, randWriteTime) = Random4K(handle, small, size, write: true, options.RandomDuration, ct);

        return new SpeedResult(
            Rate(size, seqRead), Rate(size, seqWrite),
            Rate(randReadBytes, randReadTime), Rate(randWriteBytes, randWriteTime),
            randReadOps / Math.Max(randReadTime.TotalSeconds, 1e-6), randWriteOps / Math.Max(randWriteTime.TotalSeconds, 1e-6));
    }

    private static TimeSpan Sequential(SafeFileHandle handle, Memory<byte> block, long size, bool write, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        for (long offset = 0; offset < size; offset += block.Length)
        {
            ct.ThrowIfCancellationRequested();
            if (write)
            {
                RandomAccess.Write(handle, block.Span, offset);
            }
            else
            {
                RandomAccess.Read(handle, block.Span, offset);
            }
        }
        return watch.Elapsed;
    }

    private static (long Bytes, long Ops, TimeSpan Time) Random4K(SafeFileHandle handle, Memory<byte> block, long size, bool write,
        TimeSpan duration, CancellationToken ct)
    {
        var slots = size / RandomBlock;
        long ops = 0;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < duration)
        {
            ct.ThrowIfCancellationRequested();
            var offset = Random.Shared.NextInt64(slots) * RandomBlock;
            if (write)
            {
                RandomAccess.Write(handle, block.Span, offset);
            }
            else
            {
                RandomAccess.Read(handle, block.Span, offset);
            }
            ops++;
        }
        return (ops * RandomBlock, ops, watch.Elapsed);
    }

    internal static double Rate(long bytes, TimeSpan elapsed) => bytes / 1_000_000.0 / Math.Max(elapsed.TotalSeconds, 1e-6);

    /// <summary>Sequential read floor well below what any new disk of this type delivers.
    /// USB gets no verdict: it depends on the cable, port and enclosure.</summary>
    public static SpeedVerdict? Judge(PhysicalDiskInfo disk, SpeedResult r)
    {
        if (disk.Bus.Contains("USB", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, L.T("Disk over USB: speed depends on the port, cable and enclosure, so it is not compared with what is expected."));
        }
        double? floor = disk.Kind switch
        {
            DiskKind.Ssd when disk.Bus.Contains("NVMe", StringComparison.OrdinalIgnoreCase) => 1000,
            DiskKind.Ssd => 300,
            DiskKind.Hdd => 60,
            _ => null,
        };
        if (floor is not { } min)
        {
            return null;
        }
        return r.SeqReadMBps < min
            ? new(true, L.F("Read speed is below what is expected for {0} (expected above {1:N0} MB/s). Usually a nearly full disk, heat, power saving mode or a slower port or cable.", disk.KindText, min))
            : new(false, L.F("Normal speed for {0}.", disk.KindText));
    }
}
