using Avalonia;
using DriveMedic.Core;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Scanning;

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
        using var instance = new Mutex(true, @"Local\DriveMedic.Desktop", out var first);
        if (!first)
        {
            return 0;
        }
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
