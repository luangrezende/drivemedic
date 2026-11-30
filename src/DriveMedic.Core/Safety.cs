using DriveMedic.Core.Localization;

namespace DriveMedic.Core;

/// <summary>Decides what must NEVER be touched. Every destructive action goes through here before it happens.</summary>
/// <remarks>Conservative: when in doubt, it blocks. The delete recursion never crosses a link/junction (see
/// <see cref="FileOps"/>), so checking the root of each target is enough.</remarks>
public sealed class Safety
{
    // Active work folders: never entered, except for the regenerable-artifact exception.
    private static readonly HashSet<string> WorkMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".hg", ".svn", "node_modules", ".venv", "venv", "site-packages", ".idea", ".vscode",
    };

    private static readonly HashSet<string> CriticalExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sys", ".dll", ".drv", ".efi", ".ocx", ".cpl",
    };

    private static readonly string[] UserRootNames =
    [
        "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "OneDrive", "Dropbox",
        "Google Drive", "Favorites", "Links", "AppData", "AppData\\Local", "AppData\\Roaming",
        "AppData\\LocalLow",
        // Localized Windows folder names (Portuguese): Documents, Pictures, Videos, Desktop, Downloads.
        "Documentos", "Imagens", "V\u00EDdeos", "\u00C1rea de Trabalho", "Transfer\u00EAncias",
        "source", "source\\repos",
    ];

    private readonly List<string> systemRoots = [];
    private readonly List<string> allowedInsideSystem = [];
    private readonly HashSet<string> exactProtected = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> neverInside = [];

    // Protected roots that may be EMPTIED: the folder stays and each item inside is checked one by one.
    private readonly HashSet<string> emptiable = new(StringComparer.OrdinalIgnoreCase);

    public Safety(KnownFolders env, AppPaths app)
    {
        // Protects the real folders AND the sandbox ones: a test never loosens the protection of the real system.
        foreach (var k in new[] { KnownFolders.Real, env }.Distinct())
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            AddSystemRoot(k.Windows);
            AddSystemRoot(programFiles);
            AddSystemRoot(programFilesX86);
            AddSystemRoot(Path.Combine(k.ProgramData, "Microsoft", "Windows"));
            AddSystemRoot(Path.Combine(k.SystemDrive, "$Recycle.Bin"));
            AddSystemRoot(Path.Combine(k.SystemDrive, "System Volume Information"));
            AddSystemRoot(Path.Combine(k.SystemDrive, "Recovery"));
            AddSystemRoot(Path.Combine(k.SystemDrive, "Boot"));

            // Pure cache inside system areas: the only exceptions.
            allowedInsideSystem.Add(Norm(Path.Combine(k.Windows, "Temp")));
            allowedInsideSystem.Add(Norm(Path.Combine(k.Windows, "SoftwareDistribution", "Download")));
            allowedInsideSystem.Add(Norm(Path.Combine(k.ProgramData, "Microsoft", "Windows", "WER")));

            exactProtected.Add(Norm(k.UserProfile));
            exactProtected.Add(Norm(k.SystemDrive));
            exactProtected.Add(Norm(k.Temp));
            emptiable.Add(Norm(k.Temp));
            exactProtected.Add(Norm(k.ProgramData));
            foreach (var name in UserRootNames)
            {
                exactProtected.Add(Norm(Path.Combine(k.UserProfile, name)));
            }
        }
        exactProtected.Add(Norm(app.Root));
        // The running app never deletes itself (e.g. bin\ of a project that is DriveMedic).
        neverInside.Add(Norm(AppContext.BaseDirectory));
    }

    public string? ReasonUnsafe(string path)
    {
        string p;
        try
        {
            p = Norm(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return L.T("invalid path");
        }

        if (Path.GetPathRoot(p) is { } root && string.Equals(Norm(root), p, StringComparison.OrdinalIgnoreCase))
        {
            return L.T("it is the root of a drive");
        }
        if (exactProtected.Contains(p))
        {
            return L.T("it is a protected root folder");
        }
        foreach (var r in systemRoots)
        {
            if (IsWithin(p, r) && !allowedInsideSystem.Any(a => IsWithin(p, a)))
            {
                return L.F("it is inside a system area ({0})", r);
            }
        }
        foreach (var n in neverInside)
        {
            if (IsWithin(n, p) || IsWithin(p, n))
            {
                return L.T("it contains the running DriveMedic itself");
            }
        }

        var segments = p.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var checkUpTo = ProjectArtifacts.IsRegenerableArtifact(p) ? segments.Length - 1 : segments.Length;
        for (var i = 0; i < checkUpTo; i++)
        {
            if (WorkMarkers.Contains(segments[i]))
            {
                return L.F("it is inside {0} (active project or environment)", segments[i]);
            }
        }

        if (CriticalExtensions.Contains(Path.GetExtension(p)))
        {
            return L.F("it is a critical system file ({0})", Path.GetExtension(p));
        }
        return null;
    }

    public bool IsSafe(string path) => ReasonUnsafe(path) is null;

    /// <summary>Like <see cref="ReasonUnsafe"/>, for cleaning only the contents of <paramref name="dir"/>: the folder itself is not
    /// deleted, so %TEMP% can be emptied even though it is protected.</summary>
    public string? ReasonUnsafeToEmpty(string dir)
    {
        try
        {
            if (emptiable.Contains(Norm(dir)))
            {
                return null;
            }
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return L.T("invalid path");
        }
        return ReasonUnsafe(dir);
    }

    public void AssertSafeToEmpty(string dir)
    {
        if (ReasonUnsafeToEmpty(dir) is { } why)
        {
            throw new UnsafePathException($"{dir}: {why}");
        }
    }

    /// <summary>Last barrier before moving or deleting.</summary>
    public void AssertSafe(string path)
    {
        if (ReasonUnsafe(path) is { } why)
        {
            throw new UnsafePathException($"{path}: {why}");
        }
    }

    internal static string Norm(string path) => Path.GetFullPath(path).TrimEnd('\\');

    internal static bool IsWithin(string child, string parent) =>
        string.Equals(child, parent, StringComparison.OrdinalIgnoreCase)
        || child.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);

    private void AddSystemRoot(string path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            var n = Norm(path);
            systemRoots.Add(n);
            exactProtected.Add(n);
        }
    }
}

public sealed class UnsafePathException(string message) : Exception(message);

/// <summary>Build and dependency folders the ecosystem itself recreates (npm install, dotnet build...).</summary>
public static class ProjectArtifacts
{
    /// <summary>Folder name → files (or patterns) that must exist NEXT TO it.</summary>
    private static readonly Dictionary<string, string[]> Rules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["node_modules"] = ["package.json"],
        [".next"] = ["package.json"],
        [".nuxt"] = ["package.json"],
        [".turbo"] = ["package.json"],
        [".angular"] = ["package.json", "angular.json"],
        [".svelte-kit"] = ["package.json"],
        [".parcel-cache"] = ["package.json"],
        ["bin"] = ["*.csproj", "*.fsproj", "*.vbproj"],
        ["obj"] = ["*.csproj", "*.fsproj", "*.vbproj"],
        ["target"] = ["Cargo.toml", "pom.xml"],
        [".gradle"] = ["build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts"],
        [".venv"] = ["pyproject.toml", "requirements.txt", "setup.py", "Pipfile", "uv.lock"],
        ["venv"] = ["pyproject.toml", "requirements.txt", "setup.py", "Pipfile", "uv.lock"],
    };

    /// <summary>Python environments: recreatable, but the exact versions are not guaranteed. Never preselected.</summary>
    public static bool IsPythonEnv(string name) =>
        name.Equals(".venv", StringComparison.OrdinalIgnoreCase) || name.Equals("venv", StringComparison.OrdinalIgnoreCase);

    public static IEnumerable<string> Names => Rules.Keys;

    /// <summary>True if <paramref name="path"/> is a known artifact with its project file next to it.</summary>
    public static bool IsRegenerableArtifact(string path)
    {
        var name = Path.GetFileName(path.TrimEnd('\\'));
        var parent = Path.GetDirectoryName(path.TrimEnd('\\'));
        if (parent is null || !Rules.TryGetValue(name, out var markers))
        {
            return false;
        }
        // An artifact inside another (node_modules\x\node_modules) is not a project root.
        if (parent.Split('\\').Any(s => Rules.ContainsKey(s) || s.Equals(".git", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        try
        {
            return markers.Any(m => m.Contains('*', StringComparison.Ordinal)
                ? Directory.EnumerateFiles(parent, m).Any()
                : File.Exists(Path.Combine(parent, m)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
