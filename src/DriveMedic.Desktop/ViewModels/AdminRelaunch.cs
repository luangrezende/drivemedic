using System.Diagnostics;

namespace DriveMedic.Desktop.ViewModels;

/// <summary>Relaunches the app asking for administrator rights (UAC) and closes this window. If UAC is declined, carries on as is.</summary>
internal static class AdminRelaunch
{
    public static void Run()
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // the user declined UAC: carry on without admin
        }
    }
}
