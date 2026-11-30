using System.Diagnostics;
using System.Runtime.InteropServices;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core;

/// <summary>Result of measuring a folder.</summary>
public readonly record struct DirSize(long Bytes, int Files, bool Partial, DateTime Newest);

/// <summary>Result of a best-effort delete.</summary>
public sealed class DeleteOutcome
{
    public long FreedBytes { get; set; }

    public int DeletedFiles { get; set; }

    public int SkippedInUse { get; set; }

    public int SkippedRecent { get; set; }

    public List<string> Errors { get; } = [];

    public void Add(DeleteOutcome other)
    {
        FreedBytes += other.FreedBytes;
        DeletedFiles += other.DeletedFiles;
        SkippedInUse += other.SkippedInUse;
        SkippedRecent += other.SkippedRecent;
        Errors.AddRange(other.Errors.Take(Math.Max(0, 20 - Errors.Count)));
    }
}

/// <summary>Disk operations. Nothing here follows a symlink or junction: it deletes the link, never the target.</summary>
public static class FileOps
{
    private static readonly EnumerationOptions Shallow = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>Sums the size of a folder without crossing links. Stops at <paramref name="budget"/> and marks the result partial.</summary>
    public static DirSize Measure(string dir, TimeSpan budget, DateTime? ignoreNewerThan = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        long bytes = 0;
        var files = 0;
        var newest = DateTime.MinValue;
        var stack = new Stack<string>();
        stack.Push(dir);
        while (stack.Count > 0)
        {
            if (sw.Elapsed > budget || ct.IsCancellationRequested)
            {
                return new DirSize(bytes, files, true, newest);
            }
            var current = stack.Pop();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(current).EnumerateFileSystemInfos("*", Shallow);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                continue;
            }
            try
            {
                foreach (var e in entries)
                {
                    var link = (e.Attributes & FileAttributes.ReparsePoint) != 0;
                    if ((e.Attributes & FileAttributes.Directory) != 0)
                    {
                        if (!link)
                        {
                            stack.Push(e.FullName);
                        }
                        continue;
                    }
                    if (link)
                    {
                        continue;
                    }
                    var written = e.LastWriteTime;
                    if (ignoreNewerThan is { } cut && written > cut)
                    {
                        continue;
                    }
                    bytes += ((FileInfo)e).Length;
                    files++;
                    if (written > newest)
                    {
                        newest = written;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // folder vanished or lost permission mid-read: carry on with the rest
            }
        }
        return new DirSize(bytes, files, false, newest);
    }

    /// <summary>Measures several folders in parallel (the disk copes and the scan takes half the time or less).</summary>
    public static async Task<Dictionary<string, DirSize>> MeasureManyAsync(
        IEnumerable<string> dirs, TimeSpan budgetEach, DateTime? ignoreNewerThan, CancellationToken ct)
    {
        var result = new System.Collections.Concurrent.ConcurrentDictionary<string, DirSize>(StringComparer.OrdinalIgnoreCase);
        await Parallel.ForEachAsync(dirs.Distinct(StringComparer.OrdinalIgnoreCase),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8), CancellationToken = ct },
            (d, token) =>
            {
                result[d] = Measure(d, budgetEach, ignoreNewerThan, token);
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
        return new Dictionary<string, DirSize>(result, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Deletes a file or a whole folder, skipping whatever is in use. Never follows links.</summary>
    public static DeleteOutcome DeleteBestEffort(string path, CancellationToken ct = default)
    {
        var outcome = new DeleteOutcome();
        var attrs = TryAttributes(path);
        if (attrs is null)
        {
            return outcome;
        }
        if ((attrs.Value & FileAttributes.ReparsePoint) != 0)
        {
            RemoveLink(path, attrs.Value, outcome);
        }
        else if ((attrs.Value & FileAttributes.Directory) != 0)
        {
            DeleteTree(path, null, removeRoot: true, outcome, ct);
        }
        else
        {
            DeleteFile(new FileInfo(path), outcome);
        }
        return outcome;
    }

    /// <summary>Deletes the contents of <paramref name="dir"/> (the folder stays). Files newer than
    /// <paramref name="keepNewerThan"/> are kept: they may be in use right now.</summary>
    public static DeleteOutcome CleanContents(string dir, Safety safety, DateTime? keepNewerThan, CancellationToken ct = default)
    {
        var outcome = new DeleteOutcome();
        IEnumerable<FileSystemInfo> children;
        try
        {
            children = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Shallow).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            outcome.Errors.Add($"{dir}: {e.Message}");
            return outcome;
        }
        foreach (var child in children)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }
            if (safety.ReasonUnsafe(child.FullName) is { } why)
            {
                outcome.Errors.Add(L.F("{0}: blocked ({1})", child.Name, why));
                continue;
            }
            if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                RemoveLink(child.FullName, child.Attributes, outcome);
            }
            else if ((child.Attributes & FileAttributes.Directory) != 0)
            {
                DeleteTree(child.FullName, keepNewerThan, removeRoot: true, outcome, ct);
            }
            else if (keepNewerThan is { } cut && child.LastWriteTime > cut)
            {
                outcome.SkippedRecent++;
            }
            else
            {
                DeleteFile((FileInfo)child, outcome);
            }
        }
        return outcome;
    }

    private static void DeleteTree(string dir, DateTime? keepNewerThan, bool removeRoot, DeleteOutcome outcome, CancellationToken ct)
    {
        // Iterative post-order: files first, then empty folders. Folders with something in use stay.
        var order = new List<string>();
        var stack = new Stack<string>();
        stack.Push(dir);
        while (stack.Count > 0)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }
            var current = stack.Pop();
            order.Add(current);
            List<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(current).EnumerateFileSystemInfos("*", Shallow).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                outcome.SkippedInUse++;
                continue;
            }
            foreach (var e in entries)
            {
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    RemoveLink(e.FullName, e.Attributes, outcome);
                }
                else if ((e.Attributes & FileAttributes.Directory) != 0)
                {
                    stack.Push(e.FullName);
                }
                else if (keepNewerThan is { } cut && e.LastWriteTime > cut)
                {
                    outcome.SkippedRecent++;
                }
                else
                {
                    DeleteFile((FileInfo)e, outcome);
                }
            }
        }
        for (var i = order.Count - 1; i >= 0; i--)
        {
            if (i == 0 && !removeRoot)
            {
                break;
            }
            try
            {
                var info = new DirectoryInfo(order[i]);
                if ((info.Attributes & FileAttributes.ReadOnly) != 0)
                {
                    info.Attributes &= ~FileAttributes.ReadOnly;
                }
                info.Delete(recursive: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // not empty (something in use or recent) or no permission: it stays
            }
        }
    }

    private static void DeleteFile(FileInfo file, DeleteOutcome outcome)
    {
        long size;
        try
        {
            size = file.Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            size = 0;
        }
        try
        {
            if (file.IsReadOnly)
            {
                file.IsReadOnly = false;
            }
            file.Delete();
            outcome.FreedBytes += size;
            outcome.DeletedFiles++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            outcome.SkippedInUse++;
            if (outcome.Errors.Count < 20)
            {
                outcome.Errors.Add($"{file.Name}: {e.Message}");
            }
        }
    }

    private static void RemoveLink(string path, FileAttributes attrs, DeleteOutcome outcome)
    {
        try
        {
            // Directory.Delete(recursive: false) on a link/junction removes only the link, never the target.
            if ((attrs & FileAttributes.Directory) != 0)
            {
                Directory.Delete(path, recursive: false);
            }
            else
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            outcome.SkippedInUse++;
        }
    }

    private static FileAttributes? TryAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Moves without overwriting: appends " (1)", " (2)"... if the destination exists.</summary>
    public static string MoveUnique(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var target = FreeName(destination);
        if (Directory.Exists(source))
        {
            Directory.Move(source, target);
        }
        else
        {
            File.Move(source, target);
        }
        return target;
    }

    public static string FreeName(string destination)
    {
        if (!File.Exists(destination) && !Directory.Exists(destination))
        {
            return destination;
        }
        var dir = Path.GetDirectoryName(destination)!;
        var stem = Path.GetFileNameWithoutExtension(destination);
        var ext = Path.GetExtension(destination);
        for (var n = 1; n < 10_000; n++)
        {
            var alt = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(alt) && !Directory.Exists(alt))
            {
                return alt;
            }
        }
        return Path.Combine(dir, $"{stem} ({Guid.NewGuid():N}){ext}");
    }

    /// <summary>Sends to the Windows Recycle Bin through the shell API.</summary>
    public static void SendToRecycleBin(string path)
    {
        var op = new NativeMethods.SHFILEOPSTRUCT
        {
            wFunc = NativeMethods.FO_DELETE,
            pFrom = path + "\0\0",
            fFlags = NativeMethods.FOF_ALLOWUNDO | NativeMethods.FOF_NOCONFIRMATION | NativeMethods.FOF_SILENT | NativeMethods.FOF_NOERRORUI,
        };
        var rc = NativeMethods.SHFileOperation(ref op);
        if (rc != 0 || op.fAnyOperationsAborted)
        {
            throw new IOException(L.F("The Recycle Bin refused this item (code {0}); this usually happens with items larger than its quota", rc));
        }
    }

    /// <summary>Free space of the volume containing <paramref name="path"/>.</summary>
    public static long FreeSpace(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

internal static partial class NativeMethods
{
    internal const uint FO_DELETE = 3;
    internal const ushort FOF_SILENT = 0x0004;
    internal const ushort FOF_NOCONFIRMATION = 0x0010;
    internal const ushort FOF_ALLOWUNDO = 0x0040;
    internal const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    internal const uint SHERB_NOCONFIRMATION = 0x1;
    internal const uint SHERB_NOPROGRESSUI = 0x2;
    internal const uint SHERB_NOSOUND = 0x4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    internal static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);
}
