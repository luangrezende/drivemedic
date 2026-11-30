using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;

namespace Overtune.Tests;

/// <summary>The Space page keeps red for the folder that matters, not for every bar.</summary>
public sealed class SpaceLookTests
{
    [Fact]
    public async Task Only_a_folder_holding_half_or_more_gets_a_red_bar()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        var bars = await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            var window = new MainWindow { DataContext = vm, Width = 1180, Height = 780 };
            window.Show();
            DemoData.Fill(vm);
            vm.SelectedNav = vm.NavSpace;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            try
            {
                var accent = window.TryFindResource("AccentBrush", window.ActualThemeVariant, out var found) && found is ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException("AccentBrush");
                return window.GetVisualDescendants().OfType<ProgressBar>()
                    .Where(p => p.DataContext is SpaceRowViewModel)
                    .Select(p => (((SpaceRowViewModel)p.DataContext!).Percent, Red: p.Foreground is ISolidColorBrush b && b.Color == accent))
                    .ToList();
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);

        Assert.Contains(bars, b => b.Percent >= 50);
        Assert.Contains(bars, b => b.Percent < 50);
        Assert.All(bars, b => Assert.Equal(b.Percent >= 50, b.Red));
    }
}
