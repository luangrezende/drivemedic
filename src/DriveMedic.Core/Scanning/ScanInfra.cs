using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

public readonly record struct ScanProgress(string Message, double Fraction);

/// <summary>Everything a scanner needs. Tests build one with sandbox folders.</summary>
public sealed class ScanContext
{
    public ScanContext(Settings settings, KnownFolders env, AppPaths app, ICommandRunner? runner = null, bool? isAdmin = null)
    {
        Settings = settings;
        Env = env;
        App = app;
        Safety = new Safety(env, app);
        Runner = runner ?? new CommandRunner();
        IsAdmin = isAdmin ?? Elevation.IsAdmin();
    }

    public Settings Settings { get; }

    public KnownFolders Env { get; }

    public AppPaths App { get; }

    public Safety Safety { get; }

    public ICommandRunner Runner { get; }

    public bool IsAdmin { get; }

    public FileIndex Index { get; } = new();

    /// <summary>Maximum time to measure ONE folder. Huge folders end up with a "≥" size.</summary>
    public TimeSpan MeasureBudget { get; init; } = TimeSpan.FromSeconds(45);
}

public interface IScanner
{
    string Id { get; }

    string Title { get; }

    string Description { get; }

    /// <summary>Icon key in Styles.axaml.</summary>
    string Icon { get; }

    /// <summary>False when the rules are already conclusive (cache is cache): the AI would only slow things down.</summary>
    bool UseAi { get; }

    /// <summary>True for categories only some people have (developer tools): an empty result is left out instead of
    /// showing "nothing found".</summary>
    bool HiddenWhenEmpty => false;

    Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct);
}

public readonly record struct IndexedFile(string Path, long Size, DateTime Modified);

/// <summary>Walks each profile folder once and serves several scanners (installers, duplicates, big files).</summary>
public sealed class FileIndex
{
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".hg", ".svn", "__pycache__", ".venv", "venv", "site-packages",
        "$recycle.bin", "system volume information", "windowsapps", "winsxs", "bin", "obj", ".next",
    };

    private readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<IndexedFile>>> cache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<IndexedFile> Files(string root, int maxDepth, CancellationToken ct) =>
        cache.GetOrAdd($"{root}|{maxDepth}", _ => new Lazy<IReadOnlyList<IndexedFile>>(() => Walk(root, maxDepth, ct))).Value;

    private static List<IndexedFile> Walk(string root, int maxDepth, CancellationToken ct)
    {
        var list = new List<IndexedFile>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0 && !ct.IsCancellationRequested)
        {
            var (dir, depth) = stack.Pop();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options))
                {
                    if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                    if ((e.Attributes & FileAttributes.Directory) != 0)
                    {
                        if (depth + 1 < maxDepth && !Skip.Contains(e.Name) && !e.Name.StartsWith('$') && !IsManagedFolder(e.FullName))
                        {
                            stack.Push((e.FullName, depth + 1));
                        }
                        continue;
                    }
                    list.Add(new IndexedFile(e.FullName, ((FileInfo)e).Length, e.LastWriteTime));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // no access: skip
            }
        }
        return list;
    }

    /// <summary>Git repository or browser profile: the files inside belong to another tool. Deleting
    /// a "duplicate" in a repository would break the project, so the personal-file scanners stay out.</summary>
    internal static bool IsManagedFolder(string dir) =>
        Directory.Exists(Path.Combine(dir, ".git")) || File.Exists(Path.Combine(dir, ".git"))
        || File.Exists(Path.Combine(dir, "Local State")) || File.Exists(Path.Combine(dir, "Preferences"));
}

public sealed record CommandResult(int ExitCode, string Output, bool TimedOut)
{
    public bool Ok => ExitCode == 0 && !TimedOut;
}

public interface ICommandRunner
{
    Task<CommandResult> RunAsync(string exe, string args, TimeSpan timeout, CancellationToken ct, string? stdin = null);

    bool IsProcessRunning(params string[] names);

    bool Exists(string exe);

    /// <summary>Starts a program and does not wait (e.g. Ollama, which keeps running in the tray).</summary>
    void StartDetached(string exe, string args);
}

/// <summary>Runs external commands (docker, wsl, dism, diskpart) with a timeout and captured output.</summary>
public sealed class CommandRunner : ICommandRunner
{
    public async Task<CommandResult> RunAsync(string exe, string args, TimeSpan timeout, CancellationToken ct, string? stdin = null)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException(L.T("The process did not start"));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new CommandResult(-1, e.Message, false);
        }
        using (process)
        {
            if (stdin is not null)
            {
                await process.StandardInput.WriteAsync(stdin).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // already exited
                }
                ct.ThrowIfCancellationRequested();
                return new CommandResult(-1, L.T("timed out"), true);
            }
            var text = (await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false));
            // wsl.exe and some Windows commands write UTF-16: strip the nulls to keep it readable.
            return new CommandResult(process.ExitCode, text.Replace("\0", "", StringComparison.Ordinal), false);
        }
    }

    public bool IsProcessRunning(params string[] names) =>
        names.Any(n => Process.GetProcessesByName(n).Length > 0);

    public void StartDetached(string exe, string args)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) is { Length: > 0 } dir ? dir : Environment.CurrentDirectory,
        });
    }

    public bool Exists(string exe)
    {
        if (Path.IsPathRooted(exe))
        {
            return File.Exists(exe);
        }
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return path.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Any(d => File.Exists(Path.Combine(d.Trim(), exe)) || File.Exists(Path.Combine(d.Trim(), exe + ".exe")));
    }
}

public static class Elevation
{
    public static bool IsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
