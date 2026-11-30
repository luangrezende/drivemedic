using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Desktop;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;

namespace Overtune.Tests;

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
    private static readonly (string Name, Action<MainViewModel, MainWindow> Open)[] Pages =
    [
        ("0-disks", (vm, _) => vm.SelectedNav = vm.NavDisks),
        ("1-empty", (vm, _) =>
        {
            vm.SelectedNav = vm.NavClean;
            vm.ShowAiProgress(new AiSetupProgress(AiSetupStage.DownloadingModel, "Downloading the qwen2.5:3b model (only once)... 42%", 0.42));
        }),
        ("2-result", (vm, _) => vm.ShowAiProgress(new AiSetupProgress(AiSetupStage.Ready, L.F("Local AI ready ({0}).", "qwen2.5:3b")))),
        ("3-items", (vm, _) => vm.SelectedNav = vm.NavResults),
        ("4-confirm", (vm, _) => vm.CleanCommand.Execute(null)),
        ("5-history", (vm, _) =>
        {
            vm.CancelConfirmCommand.Execute(null);
            vm.SelectedNav = vm.NavHistory;
        }),
        ("6-settings", (vm, _) => vm.SelectedNav = vm.NavSettings),
        ("7-optimize", (vm, _) => vm.SelectedNav = vm.NavOptimize),
        ("8-space", (vm, _) => vm.SelectedNav = vm.NavSpace),
        ("9-diagnostics", (vm, _) =>
        {
            vm.Diagnostics.Show(DemoData.Diagnostics());
            vm.SelectedNav = vm.NavDiagnostics;
        }),
        ("10-tweaks", (vm, _) =>
        {
            vm.Tweaks.Show(DemoData.Tweaks());
            vm.SelectedNav = vm.NavTweaks;
        }),
        ("11-monitor", (vm, _) =>
        {
            DemoData.Monitor(vm);
            vm.SelectedNav = vm.NavMonitor;
        }),
        ("12-apps", (vm, _) =>
        {
            DemoData.Apps(vm);
            vm.SelectedNav = vm.NavApps;
        }),
        ("13-updates", (vm, _) =>
        {
            vm.Updates.Show(DemoData.Updates());
            vm.SelectedNav = vm.NavUpdates;
        }),
        ("14-dashboard", (vm, _) => vm.SelectedNav = vm.NavDashboard),
        ("15-notices", (vm, _) =>
        {
            vm.Tweaks.Show(DemoData.Tweaks());
            vm.Tweaks.StatusKind = NoticeKind.Success;
            vm.Tweaks.Status = L.T("Restore point created.");
            vm.Tweaks.RestartNote = L.T("Some changes show after you sign out and back in.");
            vm.SelectedNav = vm.NavTweaks;
        }),
        ("16-update-errors", (vm, _) =>
        {
            vm.Updates.Show(DemoData.Updates());
            vm.Updates.Rows[1].Error = L.T("The update took too long.");
            vm.Updates.StatusKind = NoticeKind.Attention;
            vm.Updates.Status = L.F("{0} of {1} programs updated. The others say why below.", 2, 3);
            vm.SelectedNav = vm.NavUpdates;
        }),
        ("17-no-updates", (vm, _) =>
        {
            vm.Updates.DismissStatusCommand.Execute(null);
            vm.Updates.Show([]);
            vm.SelectedNav = vm.NavUpdates;
        }),
        ("18-keyboard-focus", (vm, window) =>
        {
            vm.Tweaks.DismissStatusCommand.Execute(null);
            vm.Tweaks.RestartNote = null;
            vm.SelectedNav = vm.NavTweaks;
            Dispatcher.UIThread.RunJobs();
            window.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.IsEffectivelyVisible).Focus(NavigationMethod.Tab);
        }),
    ];

    [Fact]
    public async Task The_disks_section_shows_its_pages_as_tabs_and_reopens_the_last_one()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();

        var (tabsOnDisks, tabsOnTweaks, back, title) = await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            vm.SelectedSection = vm.NavDiskSection;
            vm.SelectedTab = vm.NavSpace;
            var onDisks = vm.Tabs.Count;
            vm.SelectedSection = vm.NavTweaks;
            var onTweaks = vm.Tabs.Count;
            vm.SelectedTab = null;
            vm.SelectedSection = vm.NavDiskSection;
            return (onDisks, onTweaks, vm.SelectedNav == vm.NavSpace, vm.PageTitle);
        }, CancellationToken.None);

        Assert.Equal(6, tabsOnDisks);
        Assert.Equal(0, tabsOnTweaks);
        Assert.True(back);
        Assert.Equal("Disks", title);
    }

    [Fact]
    public async Task Opening_a_disk_page_from_elsewhere_selects_the_disks_section()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();

        var section = await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            vm.SelectedNav = vm.NavResults;
            return vm.SelectedSection == vm.NavDiskSection;
        }, CancellationToken.None);

        Assert.True(section);
    }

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
                    var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
                    var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
                    window.Show();
                    DemoData.Fill(vm);

                    foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                    {
                        Application.Current!.RequestedThemeVariant = theme;
                        var suffix = $"{language.Code}-{(theme == ThemeVariant.Dark ? "dark" : "light")}";
                        foreach (var (name, open) in Pages)
                        {
                            open(vm, window);
                            if (name == "2-result")
                            {
                                vm.ShowScan(DemoData.Scan());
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

    private static void Capture(MainWindow window, string dir, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame was rendered.");
        frame.Save(Path.Combine(dir, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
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
