using DriveMedic.Core;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Tests;

/// <summary>A fake folder tree in %TEMP% shaped like a real profile. Removed when the test ends.</summary>
internal sealed class Sandbox : IDisposable
{
    public Sandbox()
    {
        Root = Path.Combine(Path.GetTempPath(), "dmedic-test-" + Guid.NewGuid().ToString("N")[..8]);
        Env = KnownFolders.Sandbox(Root);
        App = new AppPaths(Path.Combine(Root, "appdata"));
        foreach (var dir in new[] { Env.UserProfile, Env.LocalAppData, Env.RoamingAppData, Env.Temp, Env.Windows, Env.ProgramData, Env.Downloads, Env.Desktop, App.Root })
        {
            Directory.CreateDirectory(dir);
        }
    }

    public string Root { get; }

    public KnownFolders Env { get; }

    public AppPaths App { get; }

    public ScanContext Context(Settings? settings = null) => new(settings ?? new Settings(), Env, App, new FakeRunner(), isAdmin: false);

    public string File(string relative, int bytes = 1024, DateTime? modified = null)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[bytes]);
        if (modified is { } m)
        {
            System.IO.File.SetLastWriteTime(path, m);
        }
        return path;
    }

    public string Dir(string relative) => Directory.CreateDirectory(Path.Combine(Root, relative)).FullName;

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A file still locked must not fail the test; %TEMP% gets cleaned later.
        }
    }
}

internal sealed class FakeRunner : ICommandRunner
{
    /// <summary>Programs that "exist" on this fake PC.</summary>
    public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Started { get; } = [];

    public List<string> Ran { get; } = [];

    public Action<string>? OnStart { get; set; }

    /// <summary>Full command line of each run ("exe args").</summary>
    public List<string> Commands { get; } = [];

    /// <summary>Answers a command (exe, args); null = default failure (exit code 1, no output).</summary>
    public Func<string, string, CommandResult?>? Respond { get; set; }

    public Task<CommandResult> RunAsync(string exe, string args, TimeSpan timeout, CancellationToken ct, string? stdin = null)
    {
        Ran.Add(exe);
        Commands.Add($"{exe} {args}");
        return Task.FromResult(Respond?.Invoke(exe, args) ?? new CommandResult(1, "", false));
    }

    /// <summary>The script behind "powershell -EncodedCommand ...".</summary>
    public static string Script(string args)
    {
        var i = args.IndexOf("-EncodedCommand ", StringComparison.Ordinal);
        return i < 0 ? "" : System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(args[(i + 16)..].Trim()));
    }

    public bool IsProcessRunning(params string[] names) => false;

    public bool Exists(string exe) => Existing.Contains(exe);

    public void StartDetached(string exe, string args)
    {
        Started.Add(exe);
        OnStart?.Invoke(exe);
    }
}
