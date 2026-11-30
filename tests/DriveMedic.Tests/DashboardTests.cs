using Avalonia.Headless;
using DriveMedic.Core.Localization;
using DriveMedic.Desktop.ViewModels;

namespace DriveMedic.Tests;

public sealed class DashboardTests
{
    private static async Task<T> WithApp<T>(Func<MainViewModel, T> act)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        using var box = new Sandbox();
        return await session.Dispatch(() =>
        {
            var vm = new MainViewModel(box.App, box.Env, new FakeRunner(), isAdmin: false, prepareAi: false, registry: new FakeRegistry());
            return act(vm);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task The_app_opens_on_the_dashboard()
    {
        var onDashboard = await WithApp(vm => vm.IsDashboard);

        Assert.True(onDashboard);
    }

    [Fact]
    public async Task The_disks_tile_shows_the_worst_disk()
    {
        // The sample has a healthy SSD and a hard disk that needs attention.
        var tile = await WithApp(vm =>
        {
            DemoData.Fill(vm);
            return vm.Dashboard.DiskHealth;
        });

        Assert.Equal(TileLevel.Attention, tile.Level);
        Assert.Equal("A disk needs attention", tile.Title);
    }

    [Fact]
    public async Task The_apps_tile_counts_the_apps_to_remove_and_the_ones_removed()
    {
        var (tile, suggested) = await WithApp(vm =>
        {
            DemoData.Apps(vm);
            return (vm.Dashboard.AppsTile, vm.Apps.Suggested.Count);
        });

        Assert.True(suggested > 0);
        Assert.Equal(L.F("{0} apps you may not need", suggested), tile.Title);
        Assert.Equal("1 removed by DriveMedic", tile.Detail);
        Assert.Equal(TileLevel.Attention, tile.Level);
    }

    [Fact]
    public async Task The_tweaks_tile_counts_the_tweaks_on_and_the_ones_the_app_changed()
    {
        var tile = await WithApp(vm =>
        {
            vm.Tweaks.Show(DemoData.Tweaks());
            return vm.Dashboard.Tweaks;
        });
        var available = DemoData.Tweaks().Where(t => t.Available).ToList();

        Assert.Equal(L.F("{0} of {1} on", available.Count(t => t.IsOn), available.Count), tile.Title);
        Assert.Equal("3 changed by DriveMedic", tile.Detail);
    }

    [Fact]
    public async Task The_updates_tile_counts_the_programs_with_an_update()
    {
        var tile = await WithApp(vm =>
        {
            vm.Updates.Show(DemoData.Updates());
            return vm.Dashboard.UpdatesTile;
        });

        Assert.Equal("6 updates available", tile.Title);
        Assert.Equal(TileLevel.Attention, tile.Level);
    }

    [Fact]
    public async Task A_tile_opens_its_page()
    {
        var onApps = await WithApp(vm =>
        {
            vm.Dashboard.OpenAppsCommand.Execute(null);
            return vm.IsApps;
        });

        Assert.True(onApps);
    }
}
