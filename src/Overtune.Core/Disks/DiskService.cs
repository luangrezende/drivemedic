using Overtune.Core.Scanning;
using Overtune.Core.Localization;

namespace Overtune.Core.Disks;

public sealed record DiskScan(IReadOnlyList<DiskStatus> Disks, string? SmartNote);

/// <summary>Disk health and updates. If the S.M.A.R.T. reader (smartmontools) is missing, it installs it through winget.</summary>
/// <param name="portable">Portable mode: uses the smartctl.exe on the stick and never installs smartmontools on the PC.</param>
public sealed class DiskService(ICommandRunner runner, bool isAdmin, PortableLayout? portable = null)
{
    private static readonly string[] StartMenus =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
    ];

    public async Task<DiskScan> ScanAsync(bool allowInstall, IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report(L.T("Reading the disks..."));
        var disks = await DiskInventory.ReadAsync(runner, ct).ConfigureAwait(false);
        if (disks.Count == 0)
        {
            return new DiskScan([], L.T("Windows did not return any disks. Try opening as administrator."));
        }

        var smartctl = new SmartCtl(runner, portable?.SmartctlExe);
        var exe = smartctl.Find();
        string? note = null;
        var tried = false;
        if (exe is null && allowInstall && isAdmin && portable is null && runner.Exists("winget"))
        {
            tried = true;
            progress?.Report(L.T("Installing the disk health reader (smartmontools), just once..."));
            await runner.RunAsync("winget",
                $"install --id {SmartCtl.WingetId} --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
                TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
            exe = smartctl.Find();
        }

        var smart = new Dictionary<int, SmartData>();
        if (!isAdmin)
        {
            note = L.T("Power-on hours, data written and errors need administrator rights. Use “Reopen as administrator”.");
        }
        else if (exe is null)
        {
            note = portable is not null
                ? L.T("Showing only what Windows reports. Portable mode installs nothing: put smartctl.exe in the 'smartctl' folder next to Overtune.exe.")
                : tried
                ? L.T("Showing only what Windows reports: the health reader (smartmontools) could not be installed.")
                : L.T("Showing only what Windows reports. Power-on hours, data written and errors come from the health reader (smartmontools), which is not installed yet.");
        }
        else
        {
            progress?.Report(L.T("Reading health (S.M.A.R.T.)..."));
            smart = await smartctl.ReadAllAsync(exe, disks.Select(d => d.Number), ct).ConfigureAwait(false);
        }

        return new DiskScan([.. disks.Select(d =>
        {
            var s = smart.GetValueOrDefault(d.Number);
            var model = s?.Model is { Length: > 0 } m ? m : d.Model;
            return new DiskStatus(d, s, HealthAssessor.Assess(d, s), VendorTools.For(model));
        })], note);
    }

    public async Task<bool> IsInstalledAsync(VendorTool tool, CancellationToken ct)
    {
        if (FindShortcut(tool) is not null)
        {
            return true;
        }
        if (tool.WingetId is null || !runner.Exists("winget"))
        {
            return false;
        }
        var r = await runner.RunAsync("winget", $"list --id {tool.WingetId} --exact --accept-source-agreements --disable-interactivity",
            TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
        return r.Ok && r.Output.Contains(tool.WingetId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Installs the vendor app through winget. Returns null on success, or the reason it failed.</summary>
    public async Task<string?> InstallAsync(VendorTool tool, CancellationToken ct)
    {
        if (tool.WingetId is null)
        {
            return L.F("{0} is not available in winget. Download it from the vendor's website.", tool.Name);
        }
        if (!runner.Exists("winget"))
        {
            return L.T("winget (Microsoft App Installer) is not available on this Windows.");
        }
        var r = await runner.RunAsync("winget",
            $"install --id {tool.WingetId} --exact --source {tool.WingetSource} --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
            TimeSpan.FromMinutes(15), ct).ConfigureAwait(false);
        return r.Ok || await IsInstalledAsync(tool, ct).ConfigureAwait(false)
            ? null
            : r.TimedOut ? L.T("The installation took too long.") : L.F("winget could not install {0}.", tool.Name);
    }

    /// <summary>Opens the vendor app through its Start menu shortcut; without a shortcut, opens the website.</summary>
    public void Open(VendorTool tool)
    {
        if (FindShortcut(tool) is { } lnk)
        {
            runner.StartDetached("explorer.exe", $"\"{lnk}\"");
        }
        else
        {
            OpenUrl(tool.Url);
        }
    }

    public void OpenUrl(string url) => runner.StartDetached("explorer.exe", url);

    private static string? FindShortcut(VendorTool tool)
    {
        foreach (var root in StartMenus.Where(Directory.Exists))
        {
            try
            {
                var hit = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories)
                    .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Contains(tool.StartMenuName, StringComparison.OrdinalIgnoreCase));
                if (hit is not null)
                {
                    return hit;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // no access to this folder: try the next one
            }
        }
        return null;
    }
}
