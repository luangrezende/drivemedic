using Avalonia.Headless;
using Overtune.Core.Localization;
using Overtune.Desktop.ViewModels;

namespace Overtune.Tests;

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
        Assert.Equal("1 removed by Overtune", tile.Detail);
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
        Assert.Equal("3 changed by Overtune", tile.Detail);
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
    public async Task The_areas_that_need_attention_come_first()
    {
        // Updates needs attention; diagnostics and disks have not been read yet, so they come after it.
        var first = await WithApp(vm =>
        {
            vm.Updates.Show(DemoData.Updates());
            return vm.Dashboard.Areas[0].Name;
        });

        Assert.Equal("Updates", first);
    }

    [Fact]
    public async Task Only_an_area_that_needs_attention_offers_something_to_do()
    {
        var withAction = await WithApp(vm =>
        {
            vm.Updates.Show(DemoData.Updates());
            vm.Tweaks.Show(DemoData.Tweaks());
            return vm.Dashboard.Areas.Where(a => a.HasAction).Select(a => a.Name).ToList();
        });

        Assert.Equal(["Updates"], withAction);
    }

    [Fact]
    public async Task The_subtitle_counts_only_the_areas_that_need_attention()
    {
        // Updates needs attention; no apps to remove is fine and does not count.
        var subtitle = await WithApp(vm =>
        {
            vm.Updates.Show(DemoData.Updates());
            vm.SelectedNav = vm.NavDashboard;
            return (vm.Dashboard.AppsTile.Level, vm.PageSubtitle);
        });

        Assert.Equal((TileLevel.Good, "1 area needs attention. It comes first."), subtitle);
    }

    [Fact]
    public async Task The_subtitle_follows_the_areas_as_they_change()
    {
        var told = await WithApp(vm =>
        {
            var names = new List<string?>();
            vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
            vm.Updates.Show(DemoData.Updates());
            return names.Contains(nameof(MainViewModel.PageSubtitle));
        });

        Assert.True(told);
    }

    [Fact]
    public async Task A_row_opens_its_page()
    {
        var onApps = await WithApp(vm =>
        {
            vm.Dashboard.OpenAppsCommand.Execute(null);
            return vm.IsApps;
        });

        Assert.True(onApps);
    }
}
