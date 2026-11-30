using Avalonia;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Styling;
using Avalonia.Threading;
using DriveMedic.Core;
using DriveMedic.Core.Ai;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;
using DriveMedic.Desktop;
using DriveMedic.Desktop.ViewModels;
using DriveMedic.Desktop.Views;

namespace DriveMedic.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Opens the real window (headless), visits every page in both themes and both languages, and fails on any broken binding.
/// The images land in bin\...\screenshots for a visual check.</summary>
public sealed class UiRenderTests
{
    private static readonly (string Name, Action<MainViewModel> Open)[] Pages =
    [
        ("0-disks", vm => vm.SelectedNav = vm.NavDisks),
        ("1-empty", vm =>
        {
            vm.SelectedNav = vm.NavClean;
            vm.ShowAiProgress(new AiSetupProgress(AiSetupStage.DownloadingModel, "Downloading the qwen2.5:3b model (only once)... 42%", 0.42));
        }),
        ("2-result", vm => vm.ShowAiProgress(new AiSetupProgress(AiSetupStage.Ready, "Local AI ready (qwen2.5:3b)."))),
        ("3-items", vm => vm.SelectedNav = vm.NavResults),
        ("4-confirm", vm => vm.CleanCommand.Execute(null)),
        ("5-history", vm =>
        {
            vm.CancelConfirmCommand.Execute(null);
            vm.SelectedNav = vm.NavHistory;
        }),
        ("6-settings", vm => vm.SelectedNav = vm.NavSettings),
        ("7-optimize", vm => vm.SelectedNav = vm.NavOptimize),
        ("8-space", vm => vm.SelectedNav = vm.NavSpace),
    ];

    [Fact]
    public async Task Every_page_renders_in_both_themes_and_languages_without_binding_errors()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        var sink = new BindingErrorSink();
        var shots = Path.Combine(AppContext.BaseDirectory, "screenshots");
        if (Directory.Exists(shots))
        {
            Directory.Delete(shots, recursive: true);
        }
        Directory.CreateDirectory(shots);

        try
        {
            await session.Dispatch(() =>
            {
                Logger.Sink = sink;
                foreach (var language in L.Languages)
                {
                    // Text in XAML is resolved when a view loads, so each language gets its own window (as in the app).
                    L.Use(language.Code);
                    var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false);
                    var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
                    window.Show();
                    Fill(vm, box);

                    foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                    {
                        Application.Current!.RequestedThemeVariant = theme;
                        var suffix = $"{language.Code}-{(theme == ThemeVariant.Dark ? "dark" : "light")}";
                        foreach (var (name, open) in Pages)
                        {
                            open(vm);
                            if (name == "2-result")
                            {
                                vm.ShowScan(FakeScan(box));
                            }
                            Capture(window, shots, $"{name}-{suffix}");
                        }
                    }
                    window.Close();
                }
                return true;
            }, CancellationToken.None);
        }
        finally
        {
            L.Use(L.English);
        }

        Assert.True(sink.Errors.Count == 0, string.Join(Environment.NewLine, sink.Errors.Distinct()));
        Assert.Equal(Pages.Length * 2 * L.Languages.Count, Directory.GetFiles(shots, "*.png").Length);
    }

    private static void Fill(MainViewModel vm, Sandbox box)
    {
        var disks = DiskInventory.Parse(DiskFixtures.InventoryTwoDisks);
        vm.Disks.Show(FakeDisks(disks), alert: false);
        vm.Disks.Disks[0].ShowSpeed(new SpeedResult(3480, 2950, 62.5, 180.2, 15_250, 44_000));
        var optimize = Optimizer.ParseState(DiskFixtures.OptimizeStateJson, disks);
        vm.Optimize.Show(optimize with { Volumes = [.. optimize.Volumes.Select(v => v.Kind == DiskKind.Hdd ? v with { Fragmentation = v.Volume.Letter == 'D' ? 18 : 3 } : v)] },
            new SystemSpaceState(false, [new RestorePointStorage('C', 'C', 9_000_000_000, 9_500_000_000, null, 1_000_000_000_000)]));
        const string longName = "a-very-long-folder-name-to-check-that-the-text-is-trimmed-cleanly-on-screen";
        vm.Space.Show(box.Env.UserProfile,
        [
            new SpaceEntry(Path.Combine(box.Env.UserProfile, "AppData"), "AppData", 72L << 30, 412_000, true, false),
            new SpaceEntry(Path.Combine(box.Env.UserProfile, "Desktop"), "Desktop", 10L << 30, 88_000, true, false),
            new SpaceEntry(Path.Combine(box.Env.UserProfile, longName), longName, 7L << 30, 9_000, true, true),
            new SpaceEntry(box.Env.UserProfile, L.T("Loose files in this folder"), 200L << 20, 31, false, false),
        ]);
    }

    /// <summary>A healthy SSD (with S.M.A.R.T.) and an HDD with bad sectors, without admin rights.</summary>
    private static DiskScan FakeDisks(IReadOnlyList<PhysicalDiskInfo> disks)
    {
        var ssd = disks[0];
        var ssdSmart = SmartCtl.Parse(DiskFixtures.SmartNvme)! with { Model = ssd.Model };
        var hdd = disks[1];
        var hddSmart = SmartCtl.Parse(DiskFixtures.SmartHddBad);
        return new DiskScan(
        [
            new DiskStatus(ssd, ssdSmart, HealthAssessor.Assess(ssd, ssdSmart), VendorTools.For(ssd.Model)),
            new DiskStatus(hdd, hddSmart, HealthAssessor.Assess(hdd, hddSmart), VendorTools.For(hdd.Model)),
        ], "Power-on hours, data written and errors need administrator rights. Use \"Reopen as administrator\".");
    }

    private static void Capture(MainWindow window, string dir, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame was rendered.");
        frame.Save(Path.Combine(dir, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    /// <summary>Scan output as the scanners and the AI would produce it (sample data, not localized).</summary>
    private static ScanResult FakeScan(Sandbox box)
    {
        var result = new ScanResult { Summary = "You can safely free 31.4 GB, almost all of it caches that programs rebuild on their own. Active projects are left for you to decide." };
        var temp = new FindingGroup("temp", "Temporary files", "Leftovers from installs and programs.");
        temp.Findings.Add(new Finding { Path = box.Env.Temp, Label = "User temporary files", SizeBytes = 2_400_000_000, Reason = "Files that programs left behind.", Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Findings.Add(new Finding { Path = Path.Combine(box.Env.Windows, "Temp"), Label = "Windows temporary files", SizeBytes = 900_000_000, Reason = "Needs administrator rights.", Verdict = Verdict.Review, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Note = "1 item needs the app running as administrator.";
        var dev = new FindingGroup("dev", "Development caches", "Packages downloaded by npm, NuGet, uv...");
        dev.Findings.Add(new Finding { Path = Path.Combine(box.Env.LocalAppData, "uv", "cache"), Label = "uv cache", SizeBytes = 21_700_000_000, SizeIsPartial = true, Reason = "uv downloads again whatever it needs.", Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, Action = ActionKind.CleanContents });
        dev.Findings.Add(new Finding { Path = Path.Combine(box.Env.UserProfile, ".nuget", "packages"), Label = ".nuget\\packages", SizeBytes = 6_600_000_000, Reason = "Packages your projects use: the next build downloads them again.", Verdict = Verdict.Review, Regenerable = true, Action = ActionKind.CleanContents });
        var dup = new FindingGroup("duplicates", "Duplicate files", "Identical copies.");
        dup.Findings.Add(new Finding { Path = Path.Combine(box.Env.Downloads, "contract (1).pdf"), SizeBytes = 3_200_000, Reason = "Identical copy of Documents\\contract.pdf", Verdict = Verdict.Discard, IsSelected = true });
        dup.Findings.Add(new Finding { Path = Path.Combine(box.Env.Desktop, "logo", "final", "logo.png"), SizeBytes = 800_000, Reason = "Same as logo\\options\\logo.png", Verdict = Verdict.Keep });
        var big = new FindingGroup("big-files", "Big files", "Your largest personal files.");
        result.Groups.AddRange([temp, dev, dup, big]);
        result.Duration = TimeSpan.FromSeconds(42);
        return result;
    }

    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Add(area, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
            Add(area, messageTemplate, propertyValues);

        private void Add(string area, string template, object?[] values)
        {
            lock (Errors)
            {
                Errors.Add($"{area}: {template} [{string.Join(" | ", values)}]");
            }
        }
    }
}
