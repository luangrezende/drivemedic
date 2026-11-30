using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Overtune.Core.Localization;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;

namespace Overtune.Tests;

/// <summary>The Tweaks page shows its status and the restart note as one floating notice.</summary>
public sealed class TweakNoticeTests
{
    private static async Task<T> OnTweaks<T>(Func<TweaksViewModel, Window, T> check)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        return await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
            window.Show();
            vm.Tweaks.Show(DemoData.Tweaks());
            vm.SelectedNav = vm.NavTweaks;
            try
            {
                return check(vm.Tweaks, window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static void WithBoth(TweaksViewModel tweaks)
    {
        tweaks.StatusKind = NoticeKind.Success;
        tweaks.Status = "status";
        tweaks.RestartNote = L.T("Some changes show after you sign out and back in.");
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task A_status_and_a_restart_note_show_as_one_notice() => Assert.Equal(1, await OnTweaks((tweaks, window) =>
    {
        WithBoth(tweaks);
        return window.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("toast") && b.IsEffectivelyVisible);
    }));

    [Fact]
    public async Task Closing_the_notice_clears_the_status_and_the_restart_note() => Assert.False(await OnTweaks((tweaks, _) =>
    {
        WithBoth(tweaks);
        tweaks.DismissStatusCommand.Execute(null);
        return tweaks.HasNotice;
    }));

    [Fact]
    public async Task A_restart_note_on_its_own_is_a_yellow_notice() => Assert.True(await OnTweaks((tweaks, _) =>
    {
        tweaks.StatusKind = NoticeKind.Success;
        tweaks.RestartNote = L.T("Some changes show after you restart the PC.");
        return tweaks.HasNotice && tweaks.StatusIsAttention;
    }));
}

/// <summary>The long Tweaks list: rows set apart, the trade-off tag and the notes readable.</summary>
public sealed class TweakListLookTests
{
    private static async Task<T> OnTweaks<T>(ThemeVariant theme, Func<Window, T> check)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        return await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780, RequestedThemeVariant = theme };
            window.Show();
            vm.Tweaks.Show(DemoData.Tweaks());
            vm.SelectedNav = vm.NavTweaks;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            try
            {
                return check(window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static double Contrast(IBrush? a, IBrush? b)
    {
        static double L(IBrush? brush)
        {
            var c = Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
            static double Ch(byte v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        var (x, y) = (L(a), L(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static IBrush? PanelOf(Control c) => c.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("panel")).Background;

    [Fact]
    public async Task Every_tweak_row_after_the_first_has_a_dividing_line()
    {
        var (rows, bare) = await OnTweaks(ThemeVariant.Light, window =>
        {
            var after = window.GetVisualDescendants().OfType<ItemsControl>().Where(i => i.Classes.Contains("rows"))
                .SelectMany(i => i.GetRealizedContainers().Skip(1))
                .OfType<Avalonia.Controls.Presenters.ContentPresenter>().ToList();
            return (after.Count, after.Count(c => c.BorderThickness.Top < 1 || c.BorderBrush is null));
        });
        Assert.True(rows > 0);
        Assert.Equal(0, bare);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_trade_off_tag_reads_at_AA_contrast(string theme)
    {
        var ratio = await OnTweaks(theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light, window =>
        {
            var tag = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("tag") && b.IsEffectivelyVisible);
            var text = tag.GetVisualDescendants().OfType<TextBlock>().Single();
            return Contrast(text.Foreground, tag.Background);
        });
        Assert.True(ratio >= 4.5, $"contrast {ratio:0.00}");
    }

    [Fact]
    public async Task A_tweak_note_stands_out_more_than_its_description() => Assert.True(await OnTweaks(ThemeVariant.Light, window =>
    {
        var note = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == L.T("Needs administrator"));
        var description = ((StackPanel)note.Parent!).Children.OfType<TextBlock>().First(t => t.Classes.Contains("muted"));
        return Contrast(note.Foreground, PanelOf(note)) > Contrast(description.Foreground, PanelOf(description));
    }));
}
