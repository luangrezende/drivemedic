using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Localization;
using Overtune.Desktop;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;
using Overtune.Tests;

// Writes numbered PNG frames (10 per second) of a short tour of the app. tools\record-demo.cmd turns them into the GIF.
// Usage: dotnet run --project tools/Overtune.Demo -- <frames folder>
var output = Path.GetFullPath(args.Length > 0 ? args[0] : "demo-frames");
Directory.CreateDirectory(output);
foreach (var old in Directory.GetFiles(output, "frame-*.png"))
{
    File.Delete(old);
}

var session = HeadlessUnitTestSession.StartNew(typeof(DemoAppBuilder));
int frames;
using (var box = new Sandbox())
{
    frames = await session.Dispatch(() => new Tour(output).Run(box), CancellationToken.None);
}
Console.WriteLine($"{frames} frames in {output}");
// The headless session keeps a foreground thread alive (test hosts end the process for it), so exit explicitly.
Environment.Exit(0);

public static class DemoAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal sealed class Tour(string dir)
{
    private const int Fps = 10;
    private MainWindow window = null!;
    private int index;

    public int Run(Sandbox box)
    {
        L.Use(L.English);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        var runner = new FakeRunner();
        var vm = new MainViewModel(box.App, box.Env, runner, isAdmin: false, prepareAi: false, registry: new FakeRegistry());
        window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
        window.Show();
        DemoData.Fill(vm, withSpeed: false);
        vm.ShowAiProgress(new AiSetupProgress(AiSetupStage.Ready, L.F("Local AI ready ({0}).", "qwen2.5:3b")));

        // Diagnostics: what Windows recorded, each issue with what to do about it. The sample report goes in before the
        // page opens, as on every page here: opening a page that has nothing yet starts the real check of this PC.
        vm.Diagnostics.Show(DemoData.Diagnostics());
        vm.Diagnostics.IsLoading = true;
        vm.SelectedNav = vm.NavDiagnostics;
        foreach (var step in new[] { "Reading what Windows recorded...", "Checking the disks..." })
        {
            vm.Diagnostics.Status = step;
            Hold(0.8);
        }
        vm.Diagnostics.IsLoading = false;
        vm.Diagnostics.Show(DemoData.Diagnostics());
        Hold(2.6);
        Scroll(to: 520, seconds: 1.2);
        Hold(2.2);

        // Monitor: live readings arrive one per frame, then the spikes recorded with the program behind them.
        var samples = DemoData.MonitorSamples(150);
        vm.Monitor.Show(samples[89], samples.Take(90).ToList());
        vm.Monitor.ShowSpikes(DemoData.Spikes());
        vm.SelectedNav = vm.NavMonitor;
        foreach (var sample in samples.Skip(90))
        {
            vm.Monitor.Show(sample);
            Hold(0.1);
        }
        Scroll(to: 400, seconds: 1.0);
        Hold(2.0);

        // Disks: health first, then a speed test, then the HDD that needs attention.
        vm.SelectedNav = vm.NavDisks;
        Hold(2.2);
        var ssd = vm.Disks.Disks[0];
        ssd.SpeedBusy = true;
        foreach (var step in new[] { "Writing sequentially...", "Reading sequentially...", "Reading small scattered blocks...", "Writing small scattered blocks..." })
        {
            ssd.SpeedStatus = step;
            Hold(0.6);
        }
        ssd.SpeedBusy = false;
        ssd.ShowSpeed(DemoData.Speed);
        Hold(1.8);
        Scroll(to: 420, seconds: 1.0);
        Hold(2.0);

        // Cleanup: the scan runs, the local AI reviews it and writes a summary.
        vm.SelectedNav = vm.NavClean;
        Hold(0.8);
        vm.IsScanning = true;
        var steps = new (string Text, double Progress)[]
        {
            ("Temp files: done", 0.14), ("App cache: done", 0.32), ("Checking the Recycle Bin...", 0.5),
            ("Looking for installers...", 0.68), ("Looking for big files...", 0.82),
            ("AI is reviewing the findings...", 0.9), ("AI is writing the summary...", 0.97),
        };
        var from = 0.0;
        foreach (var (text, to) in steps)
        {
            vm.ScanStatus = text;
            for (var i = 1; i <= 4; i++)
            {
                vm.ScanProgress = (from + (to - from) * i / 4) * 100;
                Frame();
            }
            from = to;
        }
        vm.IsScanning = false;
        vm.ShowScan(DemoData.Scan());
        Hold(3.0);

        // Results: open the installers the AI reviewed and tick the one it left for you; the total updates.
        vm.SelectedNav = vm.NavResults;
        Hold(1.6);
        vm.SelectedGroup = vm.Groups.First(g => g.Group.ScannerId == "installers");
        Hold(1.4);
        vm.SelectedGroup.Group.Findings.First(f => !f.IsSelected).IsSelected = true;
        Hold(1.8);

        // Space map and optimization, the other tabs of the Disks section.
        vm.SelectedNav = vm.NavSpace;
        Hold(2.2);
        vm.SelectedNav = vm.NavOptimize;
        Hold(2.4);

        // Tweaks: one switch per Windows setting, presets, and everything can be undone.
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = vm.NavTweaks;
        Hold(2.4);
        Scroll(to: 480, seconds: 1.2);
        Hold(1.6);

        // Remove apps: preinstalled apps, the unwanted ones already checked.
        DemoData.Apps(vm);
        vm.SelectedNav = vm.NavApps;
        Hold(2.6);

        // Updates: programs with a newer version in winget, all checked, with what changed in each.
        DemoData.Updates(vm);
        vm.SelectedNav = vm.NavUpdates;
        Hold(2.2);

        // Dashboard: every area in one page, the start page of the app.
        vm.SelectedNav = vm.NavDashboard;
        Hold(3.0);

        window.Close();
        if (runner.Commands.Count > 0)
        {
            throw new InvalidOperationException($"A page ran {runner.Commands.Count} real command(s) instead of showing sample data: "
                + string.Join(", ", runner.Commands.Select(c => c.Split(' ')[0]).Distinct()));
        }
        return index;
    }

    private void Hold(double seconds)
    {
        var first = Frame();
        for (var i = 1; i < (int)Math.Round(seconds * Fps); i++)
        {
            File.Copy(first, Next());
        }
    }

    /// <summary>Scrolls the visible page with an ease-out, one frame per step.</summary>
    private void Scroll(double to, double seconds)
    {
        var viewer = window.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.IsEffectivelyVisible && v.Extent.Height > v.Viewport.Height);
        var start = viewer.Offset.Y;
        var count = (int)Math.Round(seconds * Fps);
        for (var i = 1; i <= count; i++)
        {
            var t = 1 - Math.Pow(1 - (double)i / count, 3);
            viewer.Offset = new Vector(0, start + (to - start) * t);
            Frame();
        }
    }

    private string Frame()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame was rendered.");
        var path = Next();
        frame.Save(path, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return path;
    }

    private string Next() => Path.Combine(dir, $"frame-{index++:D4}.png");
}
