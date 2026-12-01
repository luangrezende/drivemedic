using System.Diagnostics;

namespace Overtune.Desktop.ViewModels;

/// <summary>Relaunches the app asking for administrator rights (UAC). If UAC is declined, carries on as is.</summary>
internal static class AdminRelaunch
{
    /// <summary>Passed to the elevated copy: it waits for this one to close instead of exiting as a second
    /// instance, and it never asks to elevate again.</summary>
    public const string Argument = "--elevated";

    /// <summary>Relaunches elevated and closes this window.</summary>
    public static void Run()
    {
        if (Start() && Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    /// <summary>Starts an elevated copy of the app. False when UAC was declined or the app path is unknown.</summary>
    public static bool Start()
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return false;
        }
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(exe, Argument) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // the user declined UAC
            return false;
        }
    }

    /// <summary>Whether the app should reopen itself as administrator when it starts: the setting is on, it is not
    /// elevated yet, and this is not already the elevated copy (no loop if elevation does not stick). Portable mode
    /// ignores the setting: the stick must not decide how it opens on someone else's PC.</summary>
    public static bool ShouldElevateAtStart(bool isAdmin, bool alwaysAdmin, IReadOnlyList<string> args, bool portable = false) =>
        alwaysAdmin && !portable && !isAdmin && !args.Contains(Argument, StringComparer.OrdinalIgnoreCase);
}

/// <summary>One window at a time. The elevated copy started by <see cref="AdminRelaunch"/> waits for the previous
/// one to close.</summary>
internal static class SingleInstance
{
    public const string Name = @"Local\Overtune.Desktop";

    /// <summary>The mutex, owned, or null when another copy keeps it for longer than <paramref name="wait"/>.</summary>
    public static Mutex? Acquire(string name, TimeSpan wait)
    {
        var mutex = new Mutex(false, name);
        try
        {
            if (mutex.WaitOne(wait))
            {
                return mutex;
            }
        }
        catch (AbandonedMutexException)
        {
            // the previous copy exited without releasing it: it is ours now
            return mutex;
        }
        mutex.Dispose();
        return null;
    }
}
