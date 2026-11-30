using Overtune.Core.Scanning;
using Overtune.Core.Updates;
using Overtune.Desktop.ViewModels;

namespace Overtune.Tests;

public sealed class UpdateTests
{
    // What winget prints when its output is redirected: the spinner, the table, the summary lines.
    private const string English = "\r   - \r   \\ \r" + """
        Name                                 Id                           Version       Available     Source
        ----------------------------------------------------------------------------------------------------
        Mozilla Firefox (x64 en-US)          Mozilla.Firefox              131.0         132.0.1       winget
        Notepad++ (64-bit x64)               Notepad++.Notepad++          8.6.9         8.7.1         winget
        Microsoft Visual C++ 2015-2022 (x64) Microsoft.VCRedist.2015+.x64 14.38.33135.0 14.40.33810.0 winget
        App Installer                        Microsoft.AppInstaller       1.23.1911.0   1.24.25200.0  winget
        4 upgrades available.
        1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.
        """;

    private const string German = """
        Name                    ID                    Version         Verfügbar       Quelle
        ----------------------------------------------------------------------------------------
        VLC media player        VideoLAN.VLC          3.0.20          3.0.21          winget
        Zoom Workplace          Zoom.Zoom             6.1.0           6.2.5           winget
        2 Aktualisierungen verfügbar.
        """;

    private static (UpdateService Service, FakeRunner Runner) Service(Func<string, string, CommandResult?> respond)
    {
        var runner = new FakeRunner { Respond = respond };
        runner.Existing.Add("winget");
        return (new UpdateService(runner), runner);
    }

    [Fact]
    public void The_winget_table_is_read_by_column_up_to_the_summary_line()
    {
        var updates = UpdateService.Parse(English)!;

        Assert.Equal(["Mozilla.Firefox", "Notepad++.Notepad++", "Microsoft.VCRedist.2015+.x64", "Microsoft.AppInstaller"], updates.Select(u => u.Id));
        Assert.Equal(new AppUpdate("Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "131.0", "132.0.1", "winget"), updates[0]);
    }

    [Fact]
    public void The_table_is_read_in_another_windows_language()
    {
        var updates = UpdateService.Parse(German)!;

        Assert.Equal(2, updates.Count);
        Assert.Equal(new AppUpdate("Zoom Workplace", "Zoom.Zoom", "6.1.0", "6.2.5", "winget"), updates[1]);
    }

    [Fact]
    public async Task No_updates_is_an_empty_list_not_an_error()
    {
        var (service, _) = Service((_, _) => new CommandResult(unchecked((int)0x8A150014), "No installed package found matching input criteria.", false));

        Assert.Empty(await service.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Without_winget_the_list_says_so()
    {
        var service = new UpdateService(new FakeRunner());

        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListAsync(CancellationToken.None));
        Assert.Contains("winget", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_targets_the_exact_package_and_source_silently()
    {
        var (service, runner) = Service((_, _) => new CommandResult(0, "Successfully installed", false));

        var result = await service.UpdateAsync(new AppUpdate("Zoom Workplace", "Zoom.Zoom", "6.1.0", "6.2.5", "winget"), CancellationToken.None);

        Assert.True(result.Ok);
        var command = Assert.Single(runner.Commands);
        Assert.Contains("--id Zoom.Zoom --exact --source winget --silent", command, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_id_with_unsafe_characters_never_reaches_winget()
    {
        var (service, runner) = Service((_, _) => new CommandResult(0, "", false));

        var result = await service.UpdateAsync(new AppUpdate("Evil", "Zoom.Zoom & calc", "1", "2", "winget"), CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task A_failed_update_shows_what_winget_said()
    {
        var (service, _) = Service((_, _) => new CommandResult(unchecked((int)0x8A150011), "Found Zoom Workplace\r\nInstaller failed with exit code: 1603\r\n", false));

        var result = await service.UpdateAsync(new AppUpdate("Zoom Workplace", "Zoom.Zoom", "6.1.0", "6.2.5", "winget"), CancellationToken.None);

        Assert.Equal("Installer failed with exit code: 1603", result.Error);
    }

    [Fact]
    public async Task App_installer_is_updated_last_because_it_carries_winget()
    {
        var (service, runner) = Service((_, _) => new CommandResult(0, "", false));
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(English)!);

        await vm.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(4, runner.Commands.Count);
        Assert.Contains("Microsoft.AppInstaller", runner.Commands[^1], StringComparison.Ordinal);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task The_result_notice_closes_with_its_x()
    {
        var (service, _) = Service((_, _) => new CommandResult(0, "", false));
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);
        await vm.UpdateCommand.ExecuteAsync(null);
        Assert.True(vm.HasStatus);

        vm.DismissStatusCommand.Execute(null);

        Assert.False(vm.HasStatus);
    }

    [Fact]
    public async Task A_batch_where_one_update_fails_ends_with_a_yellow_notice()
    {
        var (service, _) = Service((_, args) => new CommandResult(args.Contains("Zoom.Zoom", StringComparison.Ordinal) ? 1 : 0, "", false));
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);

        await vm.UpdateCommand.ExecuteAsync(null);

        Assert.True(vm.StatusIsAttention);
        Assert.False(vm.StatusIsSuccess);
    }

    [Theory]
    [InlineData(3, 3, NoticeKind.Success)]
    [InlineData(1, 3, NoticeKind.Attention)]
    [InlineData(0, 3, NoticeKind.Problem)]
    public void A_batch_notice_is_green_when_all_worked_yellow_when_some_red_when_none(int done, int total, NoticeKind kind) =>
        Assert.Equal(kind, Notice.ForBatch(done, total));

    [Fact]
    public async Task Updating_one_program_leaves_the_others_in_the_list()
    {
        var (service, runner) = Service((_, _) => new CommandResult(0, "", false));
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);
        var zoom = vm.Rows.Single(r => r.Update.Id == "Zoom.Zoom");

        zoom.AskCommand.Execute(null);
        await zoom.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["VideoLAN.VLC"], vm.Rows.Select(r => r.Update.Id));
        Assert.Contains("Zoom.Zoom", Assert.Single(runner.Commands), StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_update_waits_for_its_own_confirmation()
    {
        var (service, runner) = Service((_, _) => new CommandResult(0, "", false));
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);

        vm.Rows[0].AskCommand.Execute(null);

        Assert.True(vm.Rows[0].IsConfirming);
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public void A_row_with_long_notes_shows_their_start_and_offers_the_rest()
    {
        var (service, _) = Service((_, _) => null);
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);

        vm.Rows[0].Notes = new ReleaseNotes(string.Join('\n', Enumerable.Repeat("- Fixes a crash when opening some videos over the network.", 5)), null);

        Assert.Equal((true, true), (vm.Rows[0].Summary.StartsWith("Fixes a crash", StringComparison.Ordinal), vm.Rows[0].CanExpand));
    }

    [Fact]
    public void A_row_with_short_notes_shows_them_whole()
    {
        var (service, _) = Service((_, _) => null);
        var vm = new UpdatesViewModel(service, isAdmin: true);
        vm.Show(UpdateService.Parse(German)!);

        vm.Rows[0].Notes = new ReleaseNotes("- Fixes a crash.\n- New subtitle options.", null);

        Assert.Equal(("Fixes a crash. New subtitle options.", false), (vm.Rows[0].Summary, vm.Rows[0].CanExpand));
    }

    [Fact]
    public void Release_notes_open_only_from_an_https_address()
    {
        var (service, runner) = Service((_, _) => null);

        service.OpenUrl("file:///C:/Windows/System32/calc.exe");
        service.OpenUrl("https://example.test/notes");

        Assert.Single(runner.Started);
    }

    [Fact]
    public void The_app_asks_to_elevate_at_start_only_when_the_setting_is_on_and_it_is_not_admin_yet()
    {
        Assert.True(AdminRelaunch.ShouldElevateAtStart(isAdmin: false, alwaysAdmin: true, []));
        Assert.False(AdminRelaunch.ShouldElevateAtStart(isAdmin: true, alwaysAdmin: true, []));
        Assert.False(AdminRelaunch.ShouldElevateAtStart(isAdmin: false, alwaysAdmin: false, []));
    }

    [Fact]
    public void The_elevated_copy_never_asks_to_elevate_again()
    {
        Assert.False(AdminRelaunch.ShouldElevateAtStart(isAdmin: false, alwaysAdmin: true, [AdminRelaunch.Argument]));
    }

    [Fact]
    public void The_elevated_copy_waits_for_the_previous_window_to_close()
    {
        var name = @"Local\Overtune.Tests." + Guid.NewGuid().ToString("N");
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var previous = new Thread(() =>
        {
            using var mutex = new Mutex(true, name);
            held.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        previous.Start();
        held.Wait();

        var acquired = false;
        var elevated = new Thread(() =>
        {
            using var mutex = SingleInstance.Acquire(name, TimeSpan.FromSeconds(10));
            acquired = mutex is not null;
            mutex?.ReleaseMutex();
        });
        elevated.Start();
        // The previous window closes only once the elevated copy is blocked waiting for it.
        while (elevated.IsAlive && (elevated.ThreadState & ThreadState.WaitSleepJoin) == 0)
        {
            Thread.Yield();
        }
        release.Set();
        elevated.Join();
        previous.Join();

        Assert.True(acquired);
    }

    [Fact]
    public void A_second_normal_start_does_not_wait()
    {
        var name = @"Local\Overtune.Tests." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.Acquire(name, TimeSpan.Zero);

        // A mutex belongs to a thread: the second start must come from another one.
        Mutex? second = null;
        var other = new Thread(() => second = SingleInstance.Acquire(name, TimeSpan.Zero));
        other.Start();
        other.Join();

        Assert.NotNull(first);
        Assert.Null(second);
        first!.ReleaseMutex();
    }
}
