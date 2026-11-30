using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Scanning;

/// <summary>Cleanups that are not "delete a folder": Recycle Bin, Docker, compacting WSL/Docker virtual disks,
/// Windows component cleanup and the hibernation file. Each one runs the official tool.</summary>
public sealed partial class SystemActionsScanner : IScanner
{
    public const string RecycleBin = "recycle-bin";
    public const string DockerPrune = "docker-prune";
    public const string VhdxCompact = "vhdx";
    public const string ComponentCleanup = "dism";
    public const string Hibernation = "hibernation";

    public string Id => "system";

    public string Title => L.T("Recycle Bin and Windows");

    public string Description => L.T("Recycle Bin, Windows update leftovers and the hibernation file (plus Docker and WSL, if you use them).");

    public string Icon => "WrenchIcon";

    public bool UseAi => false;

    public async Task<FindingGroup> ScanAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var group = new FindingGroup(Id, Title, Description);
        if (ctx.Settings.OnlyExtraFolders)
        {
            group.Note = L.T("Off: the scan is limited to the extra folders.");
            return group;
        }

        progress?.Report(new ScanProgress(L.T("Checking the Recycle Bin..."), 0.1));
        var bin = QueryRecycleBin();
        if (bin.Bytes > 0)
        {
            group.Findings.Add(Special(RecycleBin, L.T("Empty the Recycle Bin"), bin.Bytes, Verdict.Discard, false,
                L.F("{0:N0} items you already deleted. Once emptied they cannot be recovered.", bin.Items)));
        }

        progress?.Report(new ScanProgress(L.T("Asking Docker..."), 0.3));
        var docker = await DockerReclaimableAsync(ctx.Runner, ct).ConfigureAwait(false);
        if (docker is { } reclaim && reclaim > 100 * 1_048_576L)
        {
            group.Findings.Add(Special(DockerPrune, L.T("Clean Docker images and cache"), reclaim, Verdict.Review, false,
                L.T("Removes images, stopped containers, unused networks and build cache. Volumes (databases) stay. Images used by running containers stay.")));
        }

        progress?.Report(new ScanProgress(L.T("Looking for WSL and Docker virtual disks..."), 0.5));
        foreach (var (path, label) in FindVirtualDisks(ctx.Env))
        {
            var size = new FileInfo(path).Length;
            if (size < 2L * 1024 * 1024 * 1024)
            {
                continue;
            }
            group.Findings.Add(new Finding
            {
                Path = path,
                Label = L.F("Compact {0}", label),
                SizeBytes = 0,
                SizeIsPartial = true,
                Action = ActionKind.Special,
                SpecialId = VhdxCompact,
                Targets = [path],
                NeedsAdmin = true,
                Category = L.T("System"),
                Verdict = Verdict.Review,
                IsSelected = false,
                Reason = L.F("The virtual disk is {0} and never shrinks on its own. Compacting gives Windows back the space Linux already freed, without deleting anything inside. It shuts down WSL and needs Docker Desktop closed.", Bytes.Format(size)),
            });
        }

        group.Findings.Add(Special(ComponentCleanup, L.T("Clean up Windows update leftovers"), 0, Verdict.Review, true,
            L.T("Removes old versions of components that updates replaced (DISM). Safe, but afterwards already-applied updates can no longer be uninstalled. Takes a few minutes."), partial: true));

        var hiber = Path.Combine(ctx.Env.SystemDrive, "hiberfil.sys");
        var hiberSize = SafeLength(hiber);
        if (hiberSize > 1_073_741_824)
        {
            group.Findings.Add(Special(Hibernation, L.T("Turn off hibernation"), hiberSize, Verdict.Review, true,
                L.T("Windows reserves this file for hibernating. Turning it off removes the file and fast startup too (the PC boots a little slower). Turn it back on with: powercfg /h on")));
        }
        progress?.Report(new ScanProgress(L.T("System actions: done"), 1));
        return group;
    }

    /// <summary>Runs a special action. Returns (ok, message for the user).</summary>
    public static async Task<(bool Ok, string Message)> RunAsync(Finding finding, ScanContext ctx, CancellationToken ct)
    {
        if (finding.NeedsAdmin && !ctx.IsAdmin)
        {
            return (false, L.T("Needs DriveMedic to be opened as administrator."));
        }
        switch (finding.SpecialId)
        {
            case RecycleBin:
                var hr = NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null,
                    NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND);
                // E_UNEXPECTED (0x8000FFFF) shows up when the Recycle Bin is already empty.
                return hr == 0 || hr == unchecked((int)0x8000FFFF) ? (true, L.T("Recycle Bin emptied.")) : (false, L.F("Windows refused (0x{0:X8}).", hr));

            case DockerPrune:
                var prune = await ctx.Runner.RunAsync("docker", "system prune -af", TimeSpan.FromMinutes(15), ct).ConfigureAwait(false);
                if (!prune.Ok)
                {
                    return (false, L.F("docker system prune failed: {0}", Tail(prune.Output)));
                }
                await ctx.Runner.RunAsync("docker", "builder prune -af", TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
                return (true, L.F("Docker cleaned. {0}", Tail(prune.Output)));

            case VhdxCompact:
                return await CompactVhdxAsync(finding.Path, ctx.Runner, ct).ConfigureAwait(false);

            case ComponentCleanup:
                var dism = await ctx.Runner.RunAsync("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup",
                    TimeSpan.FromMinutes(60), ct).ConfigureAwait(false);
                return dism.Ok ? (true, L.T("Old Windows components removed.")) : (false, L.F("DISM failed: {0}", Tail(dism.Output)));

            case Hibernation:
                var power = await ctx.Runner.RunAsync("powercfg.exe", "/h off", TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
                return power.Ok ? (true, L.T("Hibernation turned off.")) : (false, L.F("powercfg failed: {0}", Tail(power.Output)));

            default:
                return (false, L.F("Unknown action: {0}", finding.SpecialId));
        }
    }

    internal static async Task<(bool Ok, string Message)> CompactVhdxAsync(string vhdx, ICommandRunner runner, CancellationToken ct)
    {
        if (!File.Exists(vhdx))
        {
            return (false, L.T("The virtual disk no longer exists."));
        }
        if (runner.IsProcessRunning("Docker Desktop", "com.docker.backend"))
        {
            return (false, L.T("Close Docker Desktop (tray icon → Quit) and run it again."));
        }
        var shutdown = await runner.RunAsync("wsl.exe", "--shutdown", TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (!shutdown.Ok && runner.Exists("wsl.exe"))
        {
            return (false, L.F("Could not shut down WSL: {0}", Tail(shutdown.Output)));
        }
        var script = string.Join("\r\n",
            $"select vdisk file=\"{vhdx}\"",
            "attach vdisk readonly",
            "compact vdisk",
            "detach vdisk",
            "exit");
        var result = await runner.RunAsync("diskpart.exe", "", TimeSpan.FromMinutes(60), ct, script).ConfigureAwait(false);
        // The second marker is the same message on Portuguese Windows (diskpart output is localized).
        if (!result.Ok || result.Output.Contains("DiskPart has encountered an error", StringComparison.OrdinalIgnoreCase)
            || result.Output.Contains("DiskPart encontrou um erro", StringComparison.OrdinalIgnoreCase))
        {
            // If it stopped halfway, make sure the disk is not left attached.
            await runner.RunAsync("diskpart.exe", "", TimeSpan.FromMinutes(2), ct,
                $"select vdisk file=\"{vhdx}\"\r\ndetach vdisk\r\nexit").ConfigureAwait(false);
            return (false, L.F("diskpart failed: {0}", Tail(result.Output)));
        }
        return (true, L.T("Virtual disk compacted."));
    }

    /// <summary>ext4/docker_data disks of WSL and Docker Desktop.</summary>
    internal static IEnumerable<(string Path, string Label)> FindVirtualDisks(KnownFolders env)
    {
        var found = new List<(string, string)>();
        void Add(string path, string label)
        {
            if (File.Exists(path) && !found.Any(f => string.Equals(f.Item1, path, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add((path, label));
            }
        }
        Add(Path.Combine(env.LocalAppData, "Docker", "wsl", "disk", "docker_data.vhdx"), L.T("Docker disk"));
        Add(Path.Combine(env.LocalAppData, "Docker", "wsl", "data", "ext4.vhdx"), L.T("Docker disk"));
        Add(Path.Combine(env.LocalAppData, "Docker", "wsl", "main", "ext4.vhdx"), L.T("Docker disk (system)"));
        try
        {
            var packages = Path.Combine(env.LocalAppData, "Packages");
            if (Directory.Exists(packages))
            {
                foreach (var pkg in Directory.EnumerateDirectories(packages))
                {
                    var disk = Path.Combine(pkg, "LocalState", "ext4.vhdx");
                    var name = Path.GetFileName(pkg).Split('_')[0];
                    Add(disk, L.F("WSL disk ({0})", DistroName(name)));
                }
            }
            var wsl = Path.Combine(env.LocalAppData, "wsl");
            if (Directory.Exists(wsl))
            {
                foreach (var dir in Directory.EnumerateDirectories(wsl))
                {
                    Add(Path.Combine(dir, "ext4.vhdx"), L.T("WSL disk"));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // no access: carry on with what was found
        }
        return found;
    }

    internal static async Task<long?> DockerReclaimableAsync(ICommandRunner runner, CancellationToken ct)
    {
        if (!runner.Exists("docker"))
        {
            return null;
        }
        var df = await runner.RunAsync("docker", "system df --format \"{{.Reclaimable}}\"", TimeSpan.FromSeconds(20), ct).ConfigureAwait(false);
        if (!df.Ok)
        {
            return null; // daemon stopped
        }
        return df.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Sum(ParseDockerSize);
    }

    /// <summary>"1.234GB (40%)" → bytes. Docker uses powers of 1000.</summary>
    internal static long ParseDockerSize(string text)
    {
        var m = DockerSize().Match(text);
        if (!m.Success)
        {
            return 0;
        }
        var n = double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
        var mult = m.Groups["u"].Value.ToUpperInvariant() switch
        {
            "KB" => 1e3,
            "MB" => 1e6,
            "GB" => 1e9,
            "TB" => 1e12,
            _ => 1,
        };
        return (long)(n * mult);
    }

    private static (long Bytes, long Items) QueryRecycleBin()
    {
        var info = new NativeMethods.SHQUERYRBINFO { cbSize = Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        return NativeMethods.SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    private static Finding Special(string id, string label, long bytes, Verdict verdict, bool admin, string why, bool partial = false) => new()
    {
        Path = id,
        Label = label,
        SizeBytes = bytes,
        SizeIsPartial = partial,
        Action = ActionKind.Special,
        SpecialId = id,
        NeedsAdmin = admin,
        Category = L.T("System"),
        Verdict = verdict,
        IsSelected = verdict == Verdict.Discard,
        Reason = why,
    };

    private static long SafeLength(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static string DistroName(string package) => package switch
    {
        _ when package.Contains("Ubuntu", StringComparison.OrdinalIgnoreCase) => "Ubuntu",
        _ when package.Contains("Debian", StringComparison.OrdinalIgnoreCase) => "Debian",
        _ when package.Contains("Kali", StringComparison.OrdinalIgnoreCase) => "Kali",
        _ => package,
    };

    private static string Tail(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" ", lines.TakeLast(2));
    }

    [GeneratedRegex(@"(?<n>[\d.]+)\s*(?<u>[KMGT]?B)", RegexOptions.IgnoreCase)]
    private static partial Regex DockerSize();
}
