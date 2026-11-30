using Avalonia;
using DriveMedic.Core;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Scanning;
using DriveMedic.Desktop.ViewModels;

namespace DriveMedic.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Scheduled health-alert task: runs without a window (the app is WinExe) and exits.
        if (args.Contains(HealthWatch.DesktopArgument, StringComparer.OrdinalIgnoreCase))
        {
            return CheckHealthAsync().GetAwaiter().GetResult();
        }
        // The elevated copy waits for the one that started it to close; a second normal start just exits.
        var elevated = args.Contains(AdminRelaunch.Argument, StringComparer.OrdinalIgnoreCase);
        using var instance = SingleInstance.Acquire(SingleInstance.Name, elevated ? TimeSpan.FromSeconds(30) : TimeSpan.Zero);
        if (instance is null)
        {
            return 0;
        }
        try
        {
            // "Always open as administrator": hand over to an elevated copy; if UAC is declined, open as is.
            if (AdminRelaunch.ShouldElevateAtStart(Elevation.IsAdmin(), Settings.Load(AppPaths.Default).AlwaysAdmin, args) && AdminRelaunch.Start())
            {
                return 0;
            }
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            instance.ReleaseMutex();
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();

    private static async Task<int> CheckHealthAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(9));
        var runner = new CommandRunner();
        try
        {
            var messages = await new HealthWatch(runner).CheckAsync(new DiskService(runner, Elevation.IsAdmin()),
                HealthWatch.StatePath(AppPaths.Default), cts.Token);
            return messages.Count > 0 ? 2 : 0;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException
            or System.Text.Json.JsonException or OperationCanceledException)
        {
            return 1;
        }
    }
}
