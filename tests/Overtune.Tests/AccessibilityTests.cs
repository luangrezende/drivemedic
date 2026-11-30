using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Overtune.Core.Localization;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;

namespace Overtune.Tests;

/// <summary>Keyboard and screen reader checks on the real window, headless.</summary>
public sealed class AccessibilityTests
{
    private static async Task<T> Run<T>(Func<MainViewModel, MainWindow, T> check)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        return await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
            window.Show();
            DemoData.Fill(vm);
            try
            {
                return check(vm, window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static bool ShowsFocusFrame(Control control)
    {
        control.Focus(NavigationMethod.Tab);
        Settle();
        var layer = AdornerLayer.GetAdornerLayer(control);
        return layer is not null && layer.Children.Any(a => a.IsVisible && AdornerLayer.GetAdornedElement(a) == control);
    }

    private static T First<T>(Window window, Func<T, bool>? match = null) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && (match?.Invoke(c) ?? true));

    [Fact]
    public async Task A_switch_reached_by_keyboard_shows_a_focus_frame() => Assert.True(await Run((vm, window) =>
    {
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = vm.NavTweaks;
        Settle();
        return ShowsFocusFrame(First<ToggleSwitch>(window));
    }));

    [Fact]
    public async Task A_button_reached_by_keyboard_shows_a_focus_frame() => Assert.True(await Run((vm, window) =>
    {
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = vm.NavTweaks;
        Settle();
        return ShowsFocusFrame(First<Button>(window, b => b.Classes.Contains("btn")));
    }));

    [Fact]
    public async Task A_sidebar_item_reached_by_keyboard_shows_a_focus_frame() => Assert.True(await Run((_, window) =>
    {
        Settle();
        return ShowsFocusFrame(First<ListBoxItem>(window));
    }));

    [Fact]
    public async Task A_checkbox_reached_by_keyboard_shows_a_focus_frame() => Assert.True(await Run((vm, window) =>
    {
        vm.Updates.Show(DemoData.Updates());
        vm.SelectedNav = vm.NavUpdates;
        Settle();
        return ShowsFocusFrame(First<CheckBox>(window));
    }));
    private static Button OpenConfirmFromResults(MainViewModel vm, Window window)
    {
        vm.ShowScan(DemoData.Scan());
        vm.SelectedNav = vm.NavResults;
        Settle();
        var clean = First<Button>(window, b => b.Command == vm.CleanCommand);
        clean.Focus(NavigationMethod.Tab);
        vm.CleanCommand.Execute(null);
        Settle();
        return clean;
    }

    private static bool IsInsideDialog(IInputElement? element) =>
        element is Visual v && v.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("dialog"));

    [Fact]
    public async Task Opening_the_cleanup_dialog_moves_the_keyboard_into_it() => Assert.True(await Run((vm, window) =>
    {
        OpenConfirmFromResults(vm, window);
        return IsInsideDialog(window.FocusManager?.GetFocusedElement());
    }));

    [Fact]
    public async Task The_page_behind_the_open_dialog_cannot_be_reached() => Assert.False(await Run((vm, window) =>
    {
        OpenConfirmFromResults(vm, window);
        return First<ListBoxItem>(window, i => !IsInsideDialog(i)).IsEffectivelyEnabled;
    }));

    [Fact]
    public async Task Closing_the_cleanup_dialog_gives_the_keyboard_back_to_the_clean_button() => Assert.True(await Run((vm, window) =>
    {
        var clean = OpenConfirmFromResults(vm, window);
        vm.CancelConfirmCommand.Execute(null);
        Settle();
        return window.FocusManager?.GetFocusedElement() == clean;
    }));

    [Fact]
    public async Task The_cleanup_dialog_is_announced_by_its_title() => Assert.Equal("dialog-title", await Run((vm, window) =>
    {
        OpenConfirmFromResults(vm, window);
        vm.ConfirmTitle = "dialog-title";
        Settle();
        return Avalonia.Automation.AutomationProperties.GetName(First<Border>(window, b => b.Classes.Contains("dialog")));
    }));
    private static IEnumerable<Border> Notices(Window window) =>
        window.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("toast") || b.Classes.Contains("banner") || b.Classes.Contains("alert") || b.Classes.Contains("inline-error") || b.Classes.Contains("live"));

    [Theory]
    [InlineData("tweaks")]
    [InlineData("updates")]
    [InlineData("apps")]
    [InlineData("main")]
    public async Task Every_notice_on_a_page_is_announced_when_it_appears(string page)
    {
        var silent = await Run((vm, window) =>
        {
            vm.Tweaks.Show(DemoData.Tweaks());
            vm.Updates.Show(DemoData.Updates());
            DemoData.Apps(vm);
            vm.SelectedNav = page switch
            {
                "tweaks" => vm.NavTweaks,
                "updates" => vm.NavUpdates,
                "apps" => vm.NavApps,
                _ => vm.NavDashboard,
            };
            Settle();
            var notices = Notices(window).ToList();
            Assert.NotEmpty(notices);
            return notices.Count(b => Avalonia.Automation.AutomationProperties.GetLiveSetting(b) == Avalonia.Automation.AutomationLiveSetting.Off);
        });
        Assert.Equal(0, silent);
    }

    [Fact]
    public async Task An_error_notice_interrupts_the_screen_reader() => Assert.Equal(Avalonia.Automation.AutomationLiveSetting.Assertive, await Run((vm, window) =>
    {
        Settle();
        return Avalonia.Automation.AutomationProperties.GetLiveSetting(Notices(window).First(b => b.Classes.Contains("alert")));
    }));
    private static string? TileHelp(Window window, string name) =>
        Avalonia.Automation.AutomationProperties.GetHelpText(First<Button>(window, b => b.Classes.Contains("tile") && Avalonia.Automation.AutomationProperties.GetName(b) == name));

    [Fact]
    public async Task A_dashboard_tile_tells_the_screen_reader_what_it_shows() => Assert.Contains("A disk needs attention", await Run((vm, window) =>
    {
        vm.SelectedNav = vm.NavDashboard;
        Settle();
        return TileHelp(window, "Disks");
    }));

    [Fact]
    public async Task The_monitor_tile_reads_out_the_live_numbers()
    {
        var (cpu, help) = await Run((vm, window) =>
        {
            vm.SelectedNav = vm.NavDashboard;
            Settle();
            return (vm.Monitor.Cpu.Text, TileHelp(window, "Monitor"));
        });
        Assert.Contains(cpu, help);
    }

    [Fact]
    public async Task A_gauge_reports_its_value_as_a_read_only_range() => Assert.Equal((42d, true, "Processor"), await Run((vm, window) =>
    {
        vm.SelectedNav = vm.NavDashboard;
        Settle();
        var gauge = First<Gauge>(window);
        gauge.Value = 42;
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(gauge);
        var range = Assert.IsAssignableFrom<Avalonia.Automation.Provider.IRangeValueProvider>(peer);
        return (range.Value, range.IsReadOnly, peer.GetName());
    }));

    [Fact]
    public async Task State_icons_are_hidden_from_the_screen_reader() => Assert.Empty(await Run((vm, window) =>
    {
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = vm.NavTweaks;
        Settle();
        return window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .Where(p => (p.Classes.Contains("status") || p.Classes.Contains("empty"))
                && Avalonia.Automation.AutomationProperties.GetAccessibilityView(p) != Avalonia.Automation.AccessibilityView.Raw)
            .Select(p => p.Name ?? "path").ToList();
    }));
    /// <summary>Every page with sample data, one after the other.</summary>
    private static IEnumerable<string> EveryPage(MainViewModel vm)
    {
        vm.ShowScan(DemoData.Scan());
        vm.Diagnostics.Show(DemoData.Diagnostics());
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.Updates.Show(DemoData.Updates());
        DemoData.Monitor(vm);
        DemoData.Apps(vm);
        foreach (var nav in new[]
        {
            vm.NavDashboard, vm.NavDiagnostics, vm.NavMonitor, vm.NavDisks, vm.NavClean, vm.NavResults, vm.NavOptimize,
            vm.NavSpace, vm.NavHistory, vm.NavTweaks, vm.NavUpdates, vm.NavApps, vm.NavSettings,
        })
        {
            vm.SelectedNav = nav;
            Settle();
            yield return nav.Title;
        }
    }

    [Fact]
    public async Task Everything_clickable_is_at_least_44_pixels_each_way()
    {
        var small = await Run((vm, window) =>
        {
            var found = new SortedSet<string>();
            foreach (var page in EveryPage(vm))
            {
                foreach (var c in window.GetVisualDescendants().OfType<Control>()
                    .Where(c => c is Button or ToggleButton or ToggleSwitch or ListBoxItem or ComboBox or TextBox or CheckBox && c.IsEffectivelyVisible)
                    // The scroll bar arrows belong to Fluent and the wheel or the keyboard do the same job.
                    .Where(c => c.FindAncestorOfType<ScrollBar>() is null)
                    .Where(c => c.Bounds.Height < 44 || c.Bounds.Width < 44))
                {
                    found.Add($"{page}: {c.GetType().Name}.{string.Join('.', c.Classes)} '{Avalonia.Automation.AutomationProperties.GetName(c)}' {c.Bounds.Width:0}x{c.Bounds.Height:0}");
                }
            }
            return found.ToList();
        });
        Assert.True(small.Count == 0, string.Join(Environment.NewLine, small));
    }
    [Fact]
    public async Task A_switch_answers_a_click_beside_its_track() => Assert.True(await Run((vm, window) =>
    {
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = vm.NavTweaks;
        Settle();
        var toggle = First<ToggleSwitch>(window);
        // The corner of the 44 px area, outside the 40x20 track drawn in the middle.
        var corner = toggle.TranslatePoint(new Point(1, 1), window)!.Value;
        return window.InputHitTest(corner) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(toggle);
    }));
    private static double Luminance(Color c)
    {
        static double Channel(byte v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_selected_sidebar_item_stands_out_from_the_sidebar(string theme)
    {
        var ratio = await Run((_, window) =>
        {
            var variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            Color Token(string key) => window.TryFindResource(key, variant, out var v) && v is ISolidColorBrush b ? b.Color : throw new InvalidOperationException(key);
            var (a, b) = (Luminance(Token("NavSelectedBrush")), Luminance(Token("PanelAltBrush")));
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        });
        Assert.True(ratio >= 1.2, $"contrast {ratio:0.00}");
    }
    [Fact]
    public async Task Every_banner_in_the_pages_uses_the_shared_banner_look() => Assert.Empty(await Run((vm, window) =>
    {
        var odd = new SortedSet<string>();
        foreach (var page in EveryPage(vm))
        {
            foreach (var b in window.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("infobar") && !(b.Parent is Border p && p.Classes.Contains("toast"))))
            {
                odd.Add($"{page}: {b.Classes}");
            }
        }
        return odd;
    }));

    [Fact]
    public async Task The_settings_subtitle_names_the_language_and_the_local_ai() => Assert.True(await Run((vm, _) =>
    {
        vm.SelectedNav = vm.NavSettings;
        return vm.PageSubtitle.Contains("Language", StringComparison.Ordinal) && vm.PageSubtitle.Contains("AI", StringComparison.Ordinal);
    }));

    [Fact]
    public async Task Every_page_lines_up_at_the_same_width() => Assert.Empty(await Run((vm, window) =>
    {
        var off = new SortedSet<string>();
        foreach (var page in EveryPage(vm))
        {
            foreach (var view in window.GetVisualDescendants().OfType<UserControl>()
                .Where(u => u.IsEffectivelyVisible && u.GetType().Namespace == typeof(MainWindow).Namespace && u.Name is null && u.GetType().Name.EndsWith("View", StringComparison.Ordinal))
                .Where(u => !u.GetVisualDescendants().OfType<Control>().Any(c => c.MaxWidth == 1000 && c.Margin.Right == 16)))
            {
                off.Add($"{page}: {view.GetType().Name}");
            }
        }
        return off;
    }));

    [Fact]
    public async Task The_reopen_as_administrator_buttons_have_a_border() => Assert.Empty(await Run((vm, window) =>
    {
        var flat = new SortedSet<string>();
        foreach (var page in EveryPage(vm))
        {
            foreach (var b in window.GetVisualDescendants().OfType<Button>()
                .Where(b => Avalonia.Automation.AutomationProperties.GetName(b) == L.T("Reopen as administrator") || Equals(b.Content, L.T("Reopen as administrator")))
                .Where(b => b.Classes.Contains("ghost")))
            {
                flat.Add(page);
            }
        }
        return flat;
    }));
    [Theory]
    [InlineData("optimize")]
    [InlineData("tweaks")]
    public async Task Without_administrator_rights_every_switched_off_control_says_why(string page) => Assert.Empty(await Run((vm, window) =>
    {
        vm.Tweaks.Show(DemoData.Tweaks());
        vm.SelectedNav = page == "tweaks" ? vm.NavTweaks : vm.NavOptimize;
        Settle();
        var off = window.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button { Classes: var k } && k.Contains("btn") || c is ToggleSwitch)
            .Where(c => c.IsEffectivelyVisible && !c.IsEnabled)
            .ToList();
        Assert.NotEmpty(off);
        return off.Where(c => string.IsNullOrEmpty(ToolTip.GetTip(c) as string) || !ToolTip.GetShowOnDisabled(c)
                || string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetHelpText(c)))
            .Select(c => Avalonia.Automation.AutomationProperties.GetName(c) ?? c.GetType().Name).ToList();
    }));

    [Fact]
    public async Task A_switched_off_main_button_is_neutral_not_a_faded_red() => Assert.Equal((1d, "PanelAltBrush"), await Run((vm, window) =>
    {
        vm.SelectedNav = vm.NavOptimize;
        Settle();
        var primary = First<Button>(window, b => b.Classes.Contains("primary") && !b.IsEnabled);
        var presenter = primary.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
        window.TryFindResource("PanelAltBrush", window.ActualThemeVariant, out var neutral);
        return (primary.Opacity, presenter.Background == neutral ? "PanelAltBrush" : presenter.Background?.ToString() ?? "none");
    }));
}
