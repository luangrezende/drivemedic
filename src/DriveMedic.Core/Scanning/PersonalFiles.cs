using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Roots and depth shared by the personal-file scanners, so the <see cref="FileIndex"/> walks each
/// folder only once.</summary>
internal static class PersonalFiles
{
    public const int Depth = 6;

    public static IReadOnlyList<string> Roots(ScanContext ctx, params string[] defaults) => ctx.Settings.Roots(defaults);

    public static IEnumerable<IndexedFile> Files(ScanContext ctx, IReadOnlyList<string> roots, CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            foreach (var f in ctx.Index.Files(root, Depth, ct))
            {
                if (seen.Add(f.Path))
                {
                    yield return f;
                }
            }
        }
    }

    public static Finding File(IndexedFile f, Verdict verdict, string category, string reason, bool selected = false) => new()
    {
        Path = f.Path,
        SizeBytes = f.Size,
        Modified = f.Modified,
        Action = ActionKind.Discard,
        Category = category,
        Verdict = verdict,
        IsSelected = selected,
        Reason = reason,
    };
}

/// <summary>Installers, ISOs and downloaded packages that have served their purpose.</summary>
public sealed class InstallersScanner : IScanner
{
    private static readonly HashSet<string> Installer = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi", ".msix", ".appx", ".msixbundle", ".appxbundle", ".msp" };
    private static readonly HashSet<string> DiskImage = new(StringComparer.OrdinalIgnoreCase) { ".iso", ".img", ".vhd", ".vhdx" };
    private static readonly HashSet<string> Package = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar", ".tar", ".gz", ".xz", ".cab" };

    private static readonly string[] InstallerHints =
    [
        // "instalador" is the Portuguese word for installer: it matches file names on Portuguese systems.
        "setup", "install", "installer", "instalador", "update", "updater", "redist", "vcredist", "webinstall",
        "x64", "x86", "win64", "amd64",
    ];

    public string Id => "installers";

    public string Title => L.T("Old installers");

    public string Description => L.T("Executables, ISOs and downloaded packages that have already been used.");

    public string Icon => "PackageIcon";

    public bool UseAi => true;

    public Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct) => Task.Run(() =>
    {
        var group = new FindingGroup(Id, Title, Description);
        var roots = PersonalFiles.Roots(ctx, ctx.Env.Downloads, ctx.Env.Desktop);
        progress?.Report(new ScanProgress(L.T("Looking for installers..."), 0.1));
        foreach (var f in PersonalFiles.Files(ctx, roots, ct))
        {
            if (f.Size < 1_048_576 || !ctx.Safety.IsSafe(f.Path))
            {
                continue;
            }
            if (Classify(f, ctx.Settings.InstallerDays) is { } c)
            {
                group.Findings.Add(PersonalFiles.File(f, c.Verdict, c.Category, c.Reason, c.Verdict == Verdict.Discard));
            }
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("Installers: done"), 1));
        return group;
    }, ct);

    internal static (Verdict Verdict, string Category, string Reason)? Classify(IndexedFile f, int installerDays)
    {
        var ext = Path.GetExtension(f.Path);
        var name = Path.GetFileName(f.Path).ToLowerInvariant();
        var days = Math.Max(0, (int)(DateTime.Now - f.Modified).TotalDays);
        if (DiskImage.Contains(ext))
        {
            return (days < installerDays ? Verdict.Review : Verdict.Discard, L.T("Disk image"),
                L.F("Disk image from {0} days ago. It usually gets left over after installing; check it is not your only copy.", days));
        }
        if (Installer.Contains(ext))
        {
            return days >= installerDays
                ? (Verdict.Discard, L.T("Old installer"), L.F("Installer sitting unused for {0} days. Once the program is installed, it is no longer needed.", days))
                : (Verdict.Review, L.T("Recent installer"), L.F("Downloaded {0} days ago. Maybe you still plan to install it.", days));
        }
        if (Package.Contains(ext))
        {
            if (InstallerHints.Any(name.Contains) && days >= installerDays)
            {
                return (Verdict.Discard, L.T("Program package"), L.F("Archive that looks like an installer, unused for {0} days.", days));
            }
            if (days >= installerDays * 3)
            {
                return (Verdict.Review, L.T("Old archive"), L.F("Archive unused for {0} days. Check whether it was already extracted.", days));
            }
        }
        return null;
    }
}

/// <summary>Identical files, confirmed byte by byte: size → file ends → whole content.</summary>
public sealed partial class DuplicatesScanner : IScanner
{
    private const int Chunk = 65_536;
    private const long MinBytes = 1_048_576;

    public string Id => "duplicates";

    public string Title => L.T("Duplicate files");

    public string Description => L.T("Identical copies, checked byte by byte. Only the obvious copies (like “(1)” or re-downloads) come selected.");

    public string Icon => "CopyIcon";

    public bool UseAi => false;

    public Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct) => Task.Run(() =>
    {
        var group = new FindingGroup(Id, Title, Description);
        var roots = PersonalFiles.Roots(ctx, ctx.Env.Downloads, ctx.Env.Desktop, ctx.Env.Documents, ctx.Env.Pictures, ctx.Env.Videos);
        progress?.Report(new ScanProgress(L.T("Listing files..."), 0.05));
        var bySize = PersonalFiles.Files(ctx, roots, ct)
            .Where(f => f.Size >= MinBytes && ctx.Safety.IsSafe(f.Path))
            .GroupBy(f => f.Size)
            .Where(g => g.Count() > 1)
            .ToList();

        progress?.Report(new ScanProgress(L.F("Comparing {0} candidates...", bySize.Sum(g => g.Count())), 0.3));
        var probable = bySize
            .SelectMany(g => g.Select(f => (File: f, Key: (f.Size, Hash: HashEnds(f.Path)))))
            .Where(x => x.Key.Hash is not null)
            .GroupBy(x => x.Key)
            .Where(g => g.Count() > 1)
            .ToList();

        progress?.Report(new ScanProgress(L.F("Confirming {0} files...", probable.Sum(g => g.Count())), 0.6));
        var n = 0;
        foreach (var candidates in probable)
        {
            ct.ThrowIfCancellationRequested();
            var confirmed = candidates.Select(x => (x.File, Hash: HashAll(x.File.Path, ct)))
                .Where(x => x.Hash is not null)
                .GroupBy(x => x.Hash, StringComparer.Ordinal)
                .Where(g => g.Count() > 1);
            foreach (var same in confirmed)
            {
                n++;
                var files = same.Select(x => x.File).ToList();
                var original = PickOriginal(files, ctx.Env.Downloads);
                foreach (var copy in files.Where(f => f != original))
                {
                    var obvious = IsObviousCopy(copy, original, ctx.Env.Downloads);
                    group.Findings.Add(PersonalFiles.File(copy, obvious ? Verdict.Discard : Verdict.Review, L.F("Duplicate #{0}", n),
                        obvious
                            ? L.F("Copy of {0} (checked byte by byte). The original stays.", original.Path)
                            : L.F("Same content as {0}. It may be an intentional copy (e.g. a final/options folder); check it.", original.Path),
                        selected: obvious));
                }
            }
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.F("Duplicates: {0} groups", n), 1));
        return group;
    }, ct);

    /// <summary>What stays: outside Downloads, not looking like a copy, oldest.</summary>
    internal static IndexedFile PickOriginal(IReadOnlyList<IndexedFile> files, string downloads) => files
        .OrderBy(f => Safety.IsWithin(f.Path, downloads) ? 1 : 0)
        .ThenBy(f => CopySuffix().IsMatch(Path.GetFileNameWithoutExtension(f.Path)) ? 1 : 0)
        .ThenBy(f => f.Modified)
        .First();

    /// <summary>Only "obvious" when it is "file (1).pdf" or "- Copy" next to the original, or a re-downloaded copy.</summary>
    internal static bool IsObviousCopy(IndexedFile copy, IndexedFile original, string downloads)
    {
        var sameFolder = string.Equals(Path.GetDirectoryName(copy.Path), Path.GetDirectoryName(original.Path), StringComparison.OrdinalIgnoreCase);
        if (sameFolder && CopySuffix().IsMatch(Path.GetFileNameWithoutExtension(copy.Path)))
        {
            return true;
        }
        return Safety.IsWithin(copy.Path, downloads) && !Safety.IsWithin(original.Path, downloads)
            || (sameFolder && Safety.IsWithin(copy.Path, downloads));
    }

    // Also matches the Portuguese copy markers ("C\u00F3pia"), written with a character class and an escape.
    [System.Text.RegularExpressions.GeneratedRegex(@"(\s\(\d+\)|\s-\s(Copy|C[o\u00F3]pia)(\s\(\d+\))?|\s(copy|c[o\u00F3]pia)(\s\d+)?)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex CopySuffix();

    internal static string? HashEnds(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None);
            var hash = new System.IO.Hashing.XxHash128();
            var buffer = new byte[Chunk];
            hash.Append(buffer.AsSpan(0, fs.Read(buffer)));
            if (fs.Length > Chunk * 2)
            {
                fs.Seek(-Chunk, SeekOrigin.End);
                hash.Append(buffer.AsSpan(0, fs.Read(buffer)));
            }
            return Convert.ToHexString(hash.GetCurrentHash());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string? HashAll(string path, CancellationToken ct)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
            var hash = new System.IO.Hashing.XxHash128();
            var buffer = new byte[1 << 20];
            int read;
            while ((read = fs.Read(buffer)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                hash.Append(buffer.AsSpan(0, read));
            }
            return Convert.ToHexString(hash.GetCurrentHash());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>The largest files in the user's folders. Nothing comes selected: only you know what is worth keeping.</summary>
public sealed class BigFilesScanner : IScanner
{
    private const int Limit = 200;

    public string Id => "big-files";

    public string Title => L.T("Big files");

    public string Description => L.T("The files that take up the most space in your folders. Nothing is selected: you decide.");

    public string Icon => "ScaleIcon";

    public bool UseAi => true;

    public Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct) => Task.Run(() =>
    {
        var group = new FindingGroup(Id, Title, Description);
        var min = ctx.Settings.BigFileMb * 1_048_576L;
        var roots = PersonalFiles.Roots(ctx, ctx.Env.Downloads, ctx.Env.Desktop, ctx.Env.Documents, ctx.Env.Pictures, ctx.Env.Videos);
        progress?.Report(new ScanProgress(L.T("Looking for big files..."), 0.1));
        var big = PersonalFiles.Files(ctx, roots, ct)
            .Where(f => f.Size >= min && ctx.Safety.IsSafe(f.Path))
            .OrderByDescending(f => f.Size)
            .ToList();
        foreach (var f in big.Take(Limit))
        {
            var days = Math.Max(0, (int)(DateTime.Now - f.Modified).TotalDays);
            var ext = Path.GetExtension(f.Path);
            group.Findings.Add(PersonalFiles.File(f, Verdict.Review, L.F("Big ({0})", ext.Length > 0 ? ext.ToLowerInvariant() : L.T("no extension")),
                L.F("Takes up a lot of space; modified {0} days ago.", days)));
        }
        if (big.Count > Limit)
        {
            group.Note = L.F("Showing the {0} largest of {1}.", Limit, big.Count);
        }
        progress?.Report(new ScanProgress(L.T("Big files: done"), 1));
        return group;
    }, ct);
}

/// <summary>Tidies the Downloads folder into subfolders by type. Moves, never deletes (only discards incomplete downloads).</summary>
public sealed class DownloadsScanner : IScanner
{
    // Subfolder name (localized) -> extensions it collects. Built per scan so the names follow the UI language.
    private static Dictionary<string, string[]> Categories() => new()
    {
        [L.T("Installers")] = [".exe", ".msi", ".msix", ".appx", ".msp", ".dmg", ".deb", ".rpm"],
        [L.T("Archives")] = [".zip", ".7z", ".rar", ".tar", ".gz", ".xz", ".bz2", ".cab"],
        [L.T("Documents")] = [".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".epub"],
        [L.T("Spreadsheets")] = [".xls", ".xlsx", ".ods", ".csv", ".tsv"],
        [L.T("Presentations")] = [".ppt", ".pptx", ".odp"],
        [L.T("Images")] = [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".heic", ".tif", ".tiff", ".ico"],
        [L.T("Videos")] = [".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v"],
        [L.T("Audio")] = [".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus"],
        [L.T("Disk images")] = [".iso", ".img", ".vhd", ".vhdx"],
        [L.T("Code and data")] = [".py", ".js", ".ts", ".json", ".xml", ".yml", ".yaml", ".sql", ".sh", ".ps1", ".ipynb", ".html", ".css"],
        [L.T("Fonts")] = [".ttf", ".otf", ".woff", ".woff2"],
        [L.T("Firmware and drivers")] = [".hex", ".uf2", ".dfu", ".fw", ".rom", ".bin"],
    };

    private static Dictionary<string, string> FolderMap() => Categories()
        .SelectMany(kv => kv.Value.Select(ext => (ext, kv.Key)))
        .ToDictionary(x => x.ext, x => x.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Incomplete = new(StringComparer.OrdinalIgnoreCase)
    {
        ".crdownload", ".part", ".partial", ".download", ".!ut", ".opdownload",
    };

    public string Id => "downloads";

    public string Title => L.T("Organize Downloads");

    public string Description => L.T("Splits the Downloads folder into subfolders by type. Moves, never deletes.");

    public string Icon => "DownloadIcon";

    public bool UseAi => false;

    public Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct) => Task.Run(() =>
    {
        var group = new FindingGroup(Id, Title, Description);
        var root = ctx.Env.Downloads;
        if (!Directory.Exists(root))
        {
            group.Note = L.T("Downloads folder not found.");
            return group;
        }
        var folderFor = FolderMap();
        var stale = DateTime.Now.AddDays(-1);
        foreach (var info in new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true }))
        {
            ct.ThrowIfCancellationRequested();
            if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || !ctx.Safety.IsSafe(info.FullName))
            {
                continue;
            }
            if (Incomplete.Contains(info.Extension))
            {
                // A download in progress has this extension too: only those untouched for over a day.
                if (info.LastWriteTime < stale)
                {
                    group.Findings.Add(new Finding
                    {
                        Path = info.FullName,
                        SizeBytes = info.Length,
                        Modified = info.LastWriteTime,
                        Action = ActionKind.Discard,
                        Category = L.T("Incomplete download"),
                        Verdict = Verdict.Discard,
                        IsSelected = true,
                        Reason = L.T("Download interrupted halfway. The file will not open."),
                    });
                }
                continue;
            }
            var folder = folderFor.GetValueOrDefault(info.Extension, L.T("Other"));
            group.Findings.Add(new Finding
            {
                Path = info.FullName,
                SizeBytes = info.Length,
                Modified = info.LastWriteTime,
                Action = ActionKind.Move,
                Destination = Path.Combine(root, folder),
                Category = folder,
                Verdict = Verdict.Review,
                IsSelected = false,
                Reason = L.F("Goes to {0} inside Downloads. It frees no space, it only organizes.", folder),
            });
        }
        group.Findings.Sort((a, b) => a.Action != b.Action ? a.Action.CompareTo(b.Action) : b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("Downloads: done"), 1));
        return group;
    }, ct);
}
