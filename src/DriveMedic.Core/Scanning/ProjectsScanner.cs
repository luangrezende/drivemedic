using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Code projects with build and dependency folders (node_modules, bin/obj, target, .next...).
/// One item per project. Long-idle ones come selected; active ones are left for you to decide.</summary>
public sealed class ProjectsScanner : IScanner
{
    private const int MaxDepth = 7;
    private const int MaxSourceFiles = 4000;

    private static readonly HashSet<string> DontDescend = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".hg", ".svn", ".vs", ".idea", "__pycache__", "site-packages", "AppData", "dist", "build",
        "artifacts", "build-temp", "TestResults", "packages", ".cache", ".nuget",
    };

    public string Id => "projects";

    public string Title => L.T("Code projects");

    public string Description => L.T("For developers: build folders in code projects you have not touched for a while. The next build recreates them.");

    public bool HiddenWhenEmpty => true;

    public string Icon => "FolderCodeIcon";

    public bool UseAi => false;

    internal sealed class Project(string root)
    {
        public string Root { get; } = root;

        public List<string> Artifacts { get; } = [];

        public List<string> PythonEnvs { get; } = [];
    }

    public async Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var group = new FindingGroup(Id, Title, Description);
        var roots = ctx.Settings.ProjectRoots(ctx.Env);
        progress?.Report(new ScanProgress(L.T("Looking for code projects..."), 0.05));
        var projects = await Task.Run(() => FindProjects(roots, ctx.Safety, ct), ct).ConfigureAwait(false);
        if (projects.Count == 0)
        {
            group.Note = L.F("No project with build folders found in {0}", string.Join(", ", roots.Select(Path.GetFileName)));
            return group;
        }

        var all = projects.SelectMany(p => p.Artifacts.Concat(p.PythonEnvs)).ToList();
        progress?.Report(new ScanProgress(L.F("Measuring {0} folders in {1} projects...", all.Count, projects.Count), 0.3));
        var sizes = await FileOps.MeasureManyAsync(all, ctx.MeasureBudget, null, ct).ConfigureAwait(false);
        var days = ctx.Settings.InactiveProjectDays;

        foreach (var project in projects)
        {
            ct.ThrowIfCancellationRequested();
            var last = await Task.Run(() => LastActivity(project), ct).ConfigureAwait(false);
            var idle = (int)(DateTime.Now - last).TotalDays;
            var name = ProjectName(project.Root);

            var artBytes = project.Artifacts.Sum(a => sizes[a].Bytes);
            if (artBytes >= 20 * 1_048_576)
            {
                var stale = idle >= days;
                group.Findings.Add(new Finding
                {
                    Path = project.Root,
                    Label = name,
                    IsDirectory = true,
                    SizeBytes = artBytes,
                    SizeIsPartial = project.Artifacts.Any(a => sizes[a].Partial),
                    Modified = last,
                    Action = ActionKind.DeleteTargets,
                    Targets = project.Artifacts,
                    Regenerable = true,
                    Category = L.T("Project"),
                    Verdict = stale ? Verdict.Discard : Verdict.Review,
                    IsSelected = stale,
                    Reason = Describe(project.Artifacts)
                        + " " + (stale ? L.F("Idle for {0} days.", idle) : L.F("Touched {0} days ago: deleting means reinstalling before it runs.", idle)),
                });
            }

            var envBytes = project.PythonEnvs.Sum(a => sizes[a].Bytes);
            if (envBytes >= 50 * 1_048_576)
            {
                group.Findings.Add(new Finding
                {
                    Path = project.PythonEnvs[0],
                    Label = name + " · " + L.T("Python environment"),
                    IsDirectory = true,
                    SizeBytes = envBytes,
                    SizeIsPartial = project.PythonEnvs.Any(a => sizes[a].Partial),
                    Modified = last,
                    Action = ActionKind.DeleteTargets,
                    Targets = project.PythonEnvs,
                    Regenerable = true,
                    Category = L.T("Project"),
                    Verdict = Verdict.Review,
                    IsSelected = false,
                    Reason = L.F("Python virtual environment (idle for {0} days). It can be recreated with pip/uv, but unpinned versions may change. Only delete it if you know how to recreate it.", idle),
                });
            }
        }
        group.Findings.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        progress?.Report(new ScanProgress(L.T("Projects: done"), 1));
        return group;
    }

    internal static List<Project> FindProjects(IEnumerable<string> roots, Safety safety, CancellationToken ct)
    {
        var byRoot = new Dictionary<string, Project>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((root, 0));
            while (stack.Count > 0 && !ct.IsCancellationRequested)
            {
                var (dir, depth) = stack.Pop();
                if (!seen.Add(dir))
                {
                    continue;
                }
                IEnumerable<string> subs;
                try
                {
                    subs = Directory.EnumerateDirectories(dir, "*", options).ToList();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                foreach (var sub in subs)
                {
                    var name = Path.GetFileName(sub);
                    if (ProjectArtifacts.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        if (ProjectArtifacts.IsRegenerableArtifact(sub) && safety.IsSafe(sub))
                        {
                            var owner = OwnerOf(dir);
                            if (!byRoot.TryGetValue(owner, out var project))
                            {
                                byRoot[owner] = project = new Project(owner);
                            }
                            (ProjectArtifacts.IsPythonEnv(name) ? project.PythonEnvs : project.Artifacts).Add(sub);
                        }
                        continue;
                    }
                    if (depth + 1 <= MaxDepth && !DontDescend.Contains(name) && !name.StartsWith('$'))
                    {
                        stack.Push((sub, depth + 1));
                    }
                }
            }
        }
        return [.. byRoot.Values];
    }

    /// <summary>The root of the git repository containing the folder; without git, the folder itself.</summary>
    internal static string OwnerOf(string dir)
    {
        for (var d = dir; d is not null; d = Path.GetDirectoryName(d))
        {
            if (Directory.Exists(Path.Combine(d, ".git")) || File.Exists(Path.Combine(d, ".git")))
            {
                return d;
            }
        }
        return dir;
    }

    /// <summary>Latest sign of work: newest source file (outside the artifacts) or last git command.</summary>
    internal static DateTime LastActivity(Project project)
    {
        var newest = DateTime.MinValue;
        var head = Path.Combine(project.Root, ".git", "logs", "HEAD");
        if (File.Exists(head))
        {
            newest = File.GetLastWriteTime(head);
        }
        var skip = new HashSet<string>(project.Artifacts.Concat(project.PythonEnvs), StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var stack = new Stack<string>();
        stack.Push(project.Root);
        var count = 0;
        while (stack.Count > 0 && count < MaxSourceFiles)
        {
            var dir = stack.Pop();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options))
                {
                    if (e is DirectoryInfo)
                    {
                        if (!skip.Contains(e.FullName) && !DontDescend.Contains(e.Name)
                            && !ProjectArtifacts.Names.Contains(e.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            stack.Push(e.FullName);
                        }
                        continue;
                    }
                    if (e.LastWriteTime > newest)
                    {
                        newest = e.LastWriteTime;
                    }
                    if (++count >= MaxSourceFiles)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // no access: skip
            }
        }
        return newest == DateTime.MinValue ? DateTime.Now : newest;
    }

    private static string ProjectName(string root)
    {
        var parent = Path.GetFileName(Path.GetDirectoryName(root) ?? "");
        return string.IsNullOrEmpty(parent) ? Path.GetFileName(root) : $"{Path.GetFileName(root)}  ({parent})";
    }

    private static string Describe(IReadOnlyList<string> artifacts)
    {
        var parts = artifacts
            .Select(a => Path.GetFileName(a))
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key);
        return L.F("Recreatable folders: {0}.", string.Join(", ", parts));
    }
}
