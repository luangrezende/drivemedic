using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Cache of browsers and Chromium/Electron apps (Chrome, Edge, Brave, VS Code, Discord,
/// Slack, Teams...). Finds profiles by folder shape, not by a fixed list of apps.</summary>
public sealed partial class AppCachesScanner : IScanner
{
    /// <summary>Subfolders of a Chromium profile that are pure cache.</summary>
    internal static readonly string[] CacheDirs =
    [
        "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
        "GrShaderCache", "GraphiteDawnCache", "ShaderCache", @"Service Worker\ScriptCache",
    ];

    // Large, well-known folders that hold no app profile: not worth descending into.
    private static readonly HashSet<string> SkipNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Temp", "npm-cache", "uv", "pip", "NuGet", "Docker", "ms-playwright", "Programs", "node_modules", ".git",
        "CrashDumps", "D3DSCache", "IndexedDB", "Local Storage", "Session Storage", "Extensions", "WebStorage",
        "blob_storage", "databases", "File System", "Service Worker", "Microsoft\\WindowsApps", "pnpm", "Yarn",
        "JetBrains", "go-build", "electron", "electron-builder", "Ollama", "wsl", "assembly", "Package Cache",
    };

    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Google Chrome"] = "Chrome",
        ["Microsoft Edge"] = "Edge",
        ["BraveSoftware Brave-Browser"] = "Brave",
        ["Code"] = "VS Code",
        ["discord"] = "Discord",
        ["Opera Software Opera Stable"] = "Opera",
        ["Vivaldi"] = "Vivaldi",
    };

    public string Id => "apps";

    public string Title => L.T("Browser and app cache");

    public string Description => L.T("Pages and files stored by browsers and apps. Passwords, history and logins stay.");

    public string Icon => "GlobeIcon";

    public bool UseAi => false;

    public async Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var group = new FindingGroup(Id, Title, Description);
        if (ctx.Settings.OnlyExtraFolders)
        {
            group.Note = L.T("Off: the scan is limited to the extra folders.");
            return group;
        }
        progress?.Report(new ScanProgress(L.T("Looking for browser and app profiles..."), 0.05));
        var profiles = await Task.Run(() => FindProfiles(ctx.Env, ct), ct).ConfigureAwait(false);
        var targets = profiles.ToDictionary(p => p.Dir, p => CacheDirs.Select(c => Path.Combine(p.Dir, c)).Where(Directory.Exists).ToList());
        progress?.Report(new ScanProgress(L.F("Measuring {0} profiles...", profiles.Count), 0.3));
        var sizes = await FileOps.MeasureManyAsync(targets.Values.SelectMany(t => t), ctx.MeasureBudget, null, ct).ConfigureAwait(false);

        foreach (var (dir, label) in profiles)
        {
            var list = targets[dir].Where(ctx.Safety.IsSafe).ToList();
            var bytes = list.Sum(t => sizes[t].Bytes);
            if (bytes < 5 * 1_048_576)
            {
                continue;
            }
            group.Findings.Add(new Finding
            {
                Path = dir,
                Label = label,
                IsDirectory = true,
                SizeBytes = bytes,
                SizeIsPartial = list.Any(t => sizes[t].Partial),
                Action = ActionKind.CleanContents,
                Targets = list,
                Regenerable = true,
                Category = L.T("App cache"),
                Verdict = Verdict.Discard,
                IsSelected = true,
                Reason = L.T("Cache only: the app downloads again whatever it needs. With the app open, part of it stays for next time."),
            });
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("App cache: done"), 1));
        return group;
    }

    /// <summary>Chromium/Electron and Firefox profiles inside AppData.</summary>
    internal static List<(string Dir, string Label)> FindProfiles(KnownFolders env, CancellationToken ct)
    {
        var found = new List<(string, string)>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var root in new[] { env.LocalAppData, env.RoamingAppData })
        {
            if (!Directory.Exists(root))
            {
                continue;
            }
            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((root, 0));
            while (stack.Count > 0 && !ct.IsCancellationRequested)
            {
                var (dir, depth) = stack.Pop();
                if (IsChromiumProfile(dir))
                {
                    found.Add((dir, LabelFor(root, dir)));
                }
                if (depth >= 6)
                {
                    continue;
                }
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir, "*", options))
                    {
                        var name = Path.GetFileName(sub);
                        if (!SkipNames.Contains(name) && !CacheDirs.Contains(name, StringComparer.OrdinalIgnoreCase))
                        {
                            stack.Push((sub, depth + 1));
                        }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // no access: skip
                }
            }
        }

        var firefox = Path.Combine(env.LocalAppData, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(firefox))
        {
            foreach (var profile in Directory.EnumerateDirectories(firefox))
            {
                if (Directory.Exists(Path.Combine(profile, "cache2")))
                {
                    found.Add((profile, "Firefox · " + Path.GetFileName(profile).Split('.').Last()));
                }
            }
        }
        return found;
    }

    private static bool IsChromiumProfile(string dir)
    {
        var hasCache = Directory.Exists(Path.Combine(dir, "Code Cache")) || Directory.Exists(Path.Combine(dir, "GPUCache"))
            || Directory.Exists(Path.Combine(dir, "GrShaderCache")) || Directory.Exists(Path.Combine(dir, "Cache", "Cache_Data"));
        if (!hasCache)
        {
            return false;
        }
        return File.Exists(Path.Combine(dir, "Preferences")) || File.Exists(Path.Combine(dir, "Local State"))
            || Directory.Exists(Path.Combine(dir, "Local Storage"));
    }

    private static string LabelFor(string root, string dir)
    {
        var parts = Path.GetRelativePath(root, dir).Split('\\').ToList();
        var userData = parts.FindIndex(p => p.Equals("User Data", StringComparison.OrdinalIgnoreCase));
        string app;
        string? profile = null;
        if (userData >= 0)
        {
            app = string.Join(' ', parts.Take(userData));
            if (userData < parts.Count - 1)
            {
                profile = string.Join(' ', parts.Skip(userData + 1));
            }
        }
        else
        {
            // Store apps: Packages\Company.App_hash\LocalCache\Roaming\App → "Company.App".
            app = string.Join(' ', parts
                .Where(p => !Noise.Contains(p))
                .Select(p => PackageHash().Replace(p, ""))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(2));
        }
        if (FriendlyNames.TryGetValue(app, out var nice))
        {
            app = nice;
        }
        return profile is null ? app : $"{app} · {profile}";
    }

    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
    {
        "Packages", "LocalCache", "Local", "Roaming", "LocalState", "AppData", "EBWebView", "Default",
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"_[a-z0-9]{13}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex PackageHash();
}
