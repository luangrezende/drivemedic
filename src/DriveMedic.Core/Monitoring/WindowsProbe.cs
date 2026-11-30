using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DriveMedic.Core.Monitoring;

/// <summary>Reads this PC through Win32 APIs, which do not depend on the Windows language: system times, memory
/// status, per-process times and I/O (limited query rights, so most processes are readable without administrator),
/// and disk active time from the English name of the PDH counter.</summary>
public sealed partial class WindowsProbe : ISystemProbe
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint FormatDouble = 0x200;
    private const uint MoreData = 0x800007D2;

    private readonly nint query;
    private readonly nint diskCounter;
    private readonly bool hasDisk;

    public WindowsProbe()
    {
        hasDisk = PdhOpenQueryW(null, 0, out query) == 0
            && PdhAddEnglishCounterW(query, @"\PhysicalDisk(*)\% Idle Time", 0, out diskCounter) == 0
            && PdhCollectQueryData(query) == 0;
    }

    public RawSnapshot Take()
    {
        var time = DateTime.UtcNow;
        GetSystemTimes(out var idle, out var kernel, out var user);
        var memory = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        GlobalMemoryStatusEx(ref memory);
        return new RawSnapshot(time, idle, kernel, user, (long)memory.TotalPhys, (long)memory.AvailPhys, BusiestDisk(), Processes());
    }

    /// <summary>The highest active time among the physical disks, from the change since the last reading.</summary>
    private double? BusiestDisk()
    {
        if (!hasDisk || PdhCollectQueryData(query) != 0)
        {
            return null;
        }
        uint size = 0;
        if (PdhGetFormattedCounterArrayW(diskCounter, FormatDouble, ref size, out _, 0) != MoreData || size == 0)
        {
            return null;
        }
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(diskCounter, FormatDouble, ref size, out var count, buffer) != 0)
            {
                return null;
            }
            double? busiest = null;
            // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, then CStatus and the double, which is 8-byte aligned.
            const int itemSize = 24;
            for (var i = 0; i < count; i++)
            {
                var item = buffer + (i * itemSize);
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                var status = (uint)Marshal.ReadInt32(item, 8);
                if (name == "_Total" || status != 0)
                {
                    continue;
                }
                var idleTime = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                busiest = Math.Max(busiest ?? 0, Math.Clamp(100 - idleTime, 0, 100));
            }
            return busiest;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static List<RawProcess> Processes()
    {
        var list = new List<RawProcess>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id == 0)
                {
                    continue;
                }
                long start = 0, cpu = 0, io = 0, memory = 0;
                try
                {
                    memory = p.WorkingSet64;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }
                var handle = OpenProcess(QueryLimitedInformation, false, p.Id);
                if (handle != 0)
                {
                    if (GetProcessTimes(handle, out start, out _, out var k, out var u))
                    {
                        cpu = k + u;
                    }
                    if (GetProcessIoCounters(handle, out var counters))
                    {
                        io = (long)(counters.ReadTransferCount + counters.WriteTransferCount);
                    }
                    CloseHandle(handle);
                }
                list.Add(new RawProcess(p.Id, p.ProcessName, start, cpu, io, memory));
            }
        }
        return list;
    }

    public void Dispose()
    {
        if (query != 0)
        {
            PdhCloseQuery(query);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out long idle, out long kernel, out long user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessIoCounters(nint process, out IoCounters counters);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQueryW(string? source, nint userData, out nint query);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
