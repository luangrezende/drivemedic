using System.Text.RegularExpressions;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Caches of development tools (npm, NuGet, uv, pip, Gradle, Playwright...). Everything comes back
/// by itself on the next install/restore; what is expensive to download again is left for you to decide.</summary>
public sealed partial class DevCachesScanner : IScanner
{
    private sealed record Cache(string Template, string Label, string Why, Verdict Verdict);

    private static Cache[] Caches() =>
    [
        new(@"%LOCALAPPDATA%\npm-cache", L.T("npm cache"), L.T("Packages already downloaded. npm downloads them again when needed."), Verdict.Discard),
        new(@"%APPDATA%\npm-cache", L.T("npm cache (old)"), L.T("Packages already downloaded. npm downloads them again when needed."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\Yarn\Cache", L.T("Yarn cache"), L.T("Packages already downloaded. Yarn downloads them again when needed."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\pnpm\store", L.T("pnpm store"), L.T("pnpm projects point here; the next pnpm install downloads it again."), Verdict.Review),
        new(@"%LOCALAPPDATA%\pnpm-store", L.T("pnpm store"), L.T("pnpm projects point here; the next pnpm install downloads it again."), Verdict.Review),
        new(@"%LOCALAPPDATA%\NuGet\v3-cache", L.T("NuGet HTTP cache"), L.T("NuGet download responses. It comes back by itself."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\NuGet\http-cache", L.T("NuGet HTTP cache"), L.T("NuGet download responses. It comes back by itself."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\NuGet\Cache", L.T("NuGet cache (old)"), L.T("Packages downloaded by old NuGet versions."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\NuGet\plugins-cache", L.T("NuGet plugins cache"), L.T("It comes back by itself."), Verdict.Discard),
        new(@"%USERPROFILE%\.nuget\packages", L.T("NuGet packages (all projects)"),
            L.T("The next dotnet restore downloads again what each project uses. Needs internet."), Verdict.Review),
        new(@"%LOCALAPPDATA%\pip\cache", L.T("pip cache"), L.T("Downloaded Python packages. pip downloads them again when needed."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\uv\cache", L.T("uv cache"),
            L.T("Python packages downloaded by uv. Environments already created keep working."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\go-build", L.T("Go build cache"), L.T("Go rebuilds when needed."), Verdict.Discard),
        new(@"%USERPROFILE%\.cargo\registry\cache", L.T("Cargo cache"), L.T("Downloaded crates. Cargo downloads them again."), Verdict.Discard),
        new(@"%USERPROFILE%\.gradle\caches", L.T("Gradle caches"), L.T("Gradle dependencies and builds. The next build downloads them again."), Verdict.Review),
        new(@"%USERPROFILE%\.gradle\wrapper\dists", L.T("Downloaded Gradle versions"), L.T("Each project downloads the version it needs."), Verdict.Review),
        new(@"%USERPROFILE%\.gradle\daemon", L.T("Gradle daemon logs"), L.T("Just old logs."), Verdict.Discard),
        new(@"%USERPROFILE%\.m2\repository", L.T("Local Maven repository"), L.T("The next build downloads the dependencies again."), Verdict.Review),
        new(@"%USERPROFILE%\.cache\huggingface", L.T("Hugging Face models"),
            L.T("AI models downloaded by Python scripts. Whatever uses them downloads again (usually large)."), Verdict.Review),
        new(@"%APPDATA%\Code\CachedExtensionVSIXs", L.T("VS Code extension installers"), L.T("Copies of extensions already installed."), Verdict.Discard),
        new(@"%APPDATA%\Code\CachedData", L.T("VS Code code cache"), L.T("Recreated by VS Code."), Verdict.Discard),
        new(@"%APPDATA%\Code\logs", L.T("VS Code logs"), L.T("Just old logs."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\electron\Cache", L.T("Electron cache"), L.T("Binaries downloaded by Electron builds."), Verdict.Discard),
        new(@"%LOCALAPPDATA%\electron-builder\Cache", L.T("electron-builder cache"), L.T("Binaries downloaded by Electron builds."), Verdict.Discard),
    ];

    public string Id => "dev";

    public string Title => L.T("Development caches");

    public string Description => L.T("For developers: packages downloaded by programming tools. Everything comes back on the next install or build.");

    public bool HiddenWhenEmpty => true;

    public string Icon => "CodeIcon";

    public bool UseAi => false;

    public async Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var group = new FindingGroup(Id, Title, Description);
        if (ctx.Settings.OnlyExtraFolders)
        {
            group.Note = L.T("Off: the scan is limited to the extra folders.");
            return group;
        }
        var existing = Caches().Select(c => (Cache: c, Dir: ctx.Env.Expand(c.Template)))
            .Where(x => Directory.Exists(x.Dir) && ctx.Safety.IsSafe(x.Dir))
            .GroupBy(x => x.Dir, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        var playwright = OldPlaywrightBuilds(Path.Combine(ctx.Env.LocalAppData, "ms-playwright")).Where(ctx.Safety.IsSafe).ToList();

        progress?.Report(new ScanProgress(L.F("Measuring {0} caches...", existing.Count + playwright.Count), 0.1));
        var sizes = await FileOps.MeasureManyAsync(existing.Select(x => x.Dir).Concat(playwright), ctx.MeasureBudget, null, ct).ConfigureAwait(false);

        foreach (var (cache, dir) in existing)
        {
            var size = sizes[dir];
            if (size.Bytes < 10 * 1_048_576)
            {
                continue;
            }
            group.Findings.Add(new Finding
            {
                Path = dir,
                Label = cache.Label,
                IsDirectory = true,
                SizeBytes = size.Bytes,
                SizeIsPartial = size.Partial,
                Modified = size.Newest == DateTime.MinValue ? DateTime.Now : size.Newest,
                Action = ActionKind.CleanContents,
                Targets = [dir],
                Regenerable = true,
                Category = L.T("Dev cache"),
                Verdict = cache.Verdict,
                IsSelected = cache.Verdict == Verdict.Discard,
                Reason = cache.Why,
            });
        }

        var oldBytes = playwright.Sum(p => sizes[p].Bytes);
        if (oldBytes >= 10 * 1_048_576)
        {
            group.Findings.Add(new Finding
            {
                Path = Path.Combine(ctx.Env.LocalAppData, "ms-playwright"),
                Label = L.T("Old Playwright browsers"),
                IsDirectory = true,
                SizeBytes = oldBytes,
                Action = ActionKind.DeleteTargets,
                Targets = playwright,
                Regenerable = true,
                Category = L.T("Dev cache"),
                Verdict = Verdict.Discard,
                IsSelected = true,
                Reason = L.F("Superseded versions: {0}. The newest of each browser stays.", string.Join(", ", playwright.Select(Path.GetFileName))),
            });
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("Development caches: done"), 1));
        return group;
    }

    /// <summary>Playwright builds (chromium-1247, ffmpeg-1011...) that are not the newest of their kind.</summary>
    internal static IEnumerable<string> OldPlaywrightBuilds(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }
        return Directory.EnumerateDirectories(root)
            .Select(d => (Dir: d, Match: BuildName().Match(Path.GetFileName(d))))
            .Where(x => x.Match.Success)
            .GroupBy(x => x.Match.Groups["kind"].Value, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g =>
            {
                var ordered = g.OrderByDescending(x => int.Parse(x.Match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
                return ordered.Skip(1).Select(x => x.Dir);
            })
            .ToList();
    }

    [GeneratedRegex(@"^(?<kind>[a-z_]+)-(?<n>\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex BuildName();
}
