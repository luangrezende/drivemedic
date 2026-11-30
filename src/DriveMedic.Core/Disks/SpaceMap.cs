using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

/// <summary>A map row: a folder (can be opened) or the "loose files" of the current folder.</summary>
public sealed record SpaceEntry(string Path, string Name, long Bytes, int Files, bool IsFolder, bool Partial);

/// <summary>What takes the most space inside a folder, like WinDirStat, but one level at a time (fast and navigable).</summary>
public static class SpaceMap
{
    /// <summary>Measures each subfolder in parallel and reports each one that finishes (the screen fills in as it goes).</summary>
    public static async Task<IReadOnlyList<SpaceEntry>> MeasureAsync(
        string root, TimeSpan budgetEach, IProgress<SpaceEntry>? progress, CancellationToken ct)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };
        var dirs = new List<string>();
        long looseBytes = 0;
        var looseFiles = 0;
        foreach (var e in new DirectoryInfo(root).EnumerateFileSystemInfos("*", options))
        {
            if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            if ((e.Attributes & FileAttributes.Directory) != 0)
            {
                dirs.Add(e.FullName);
            }
            else
            {
                looseBytes += ((FileInfo)e).Length;
                looseFiles++;
            }
        }

        var result = new System.Collections.Concurrent.ConcurrentBag<SpaceEntry>();
        if (looseFiles > 0)
        {
            var loose = new SpaceEntry(root, L.T("Loose files in this folder"), looseBytes, looseFiles, false, false);
            result.Add(loose);
            progress?.Report(loose);
        }
        await Parallel.ForEachAsync(dirs,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8), CancellationToken = ct },
            (dir, token) =>
            {
                var size = FileOps.Measure(dir, budgetEach, null, token);
                var entry = new SpaceEntry(dir, System.IO.Path.GetFileName(dir), size.Bytes, size.Files, true, size.Partial);
                result.Add(entry);
                progress?.Report(entry);
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
        return [.. result.OrderByDescending(e => e.Bytes)];
    }
}
