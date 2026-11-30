using Overtune.Core;
using Overtune.Core.Disks;
using Overtune.Core.Scanning;

namespace Overtune.Tests;

public sealed class SystemSpaceTests
{
    private const string Unbounded = "18446744073709551615";

    [Fact]
    public void Most_system_files_compressed_by_wof_means_compact_os() =>
        Assert.True(SystemSpace.Decide([true, true, true, false, null]));

    [Fact]
    public void Too_few_readable_system_files_gives_no_answer() =>
        Assert.Null(SystemSpace.Decide([true, null, null, null]));

    [Fact]
    public void Real_windows_folder_gives_an_answer() =>
        Assert.NotNull(SystemSpace.IsCompactOs(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));

    [Fact]
    public void Unbounded_restore_point_storage_can_be_limited()
    {
        var s = Assert.Single(SystemSpace.ParseRestorePoints(
            $$"""[{"Letter":"C:","On":"C:","Size":"250000000000","Used":"9000000000","Allocated":"9500000000","Max":"{{Unbounded}}"}]"""));
        Assert.Equal('C', s.Letter);
        Assert.Null(s.Max);
        Assert.True(s.CanLimit);
        Assert.Equal(12_500_000_000, s.SuggestedMax);
    }

    [Fact]
    public void Restore_points_already_at_the_suggested_cap_are_left_alone()
    {
        var s = Assert.Single(SystemSpace.ParseRestorePoints(
            """{"Letter":"D:","On":"D:","Size":"1000000000000","Used":"1","Allocated":"1","Max":"50000000000"}"""));
        Assert.False(s.CanLimit);
    }

    [Fact]
    public async Task Limit_targets_the_volume_and_where_its_copies_live()
    {
        var runner = new FakeRunner { Respond = (_, _) => new CommandResult(0, "", false) };
        var s = new RestorePointStorage('D', 'C', 1, 1, null, 100);
        await new SystemSpace(runner).LimitRestorePointsAsync(s, 5, CancellationToken.None);
        Assert.Equal("vssadmin.exe Resize ShadowStorage /For=D: /On=C: /MaxSize=5%", Assert.Single(runner.Commands));
    }
}

public sealed class SpeedTestTests
{
    private static readonly PhysicalDiskInfo Nvme = new() { Kind = DiskKind.Ssd, Bus = "NVMe" };

    private static SpeedResult Read(double seqRead) => new(seqRead, 900, 40, 120, 10_000, 30_000);

    [Fact]
    public async Task Small_real_run_measures_everything_and_removes_its_file()
    {
        var folder = Directory.CreateTempSubdirectory("overtune-speed-").FullName;
        try
        {
            var r = await SpeedTest.RunAsync(folder, new SpeedOptions(8L << 20, TimeSpan.FromMilliseconds(100)), null, CancellationToken.None);
            Assert.All(new[] { r.SeqReadMBps, r.SeqWriteMBps, r.RandomReadMBps, r.RandomWriteMBps, r.RandomReadIops, r.RandomWriteIops },
                v => Assert.True(v > 0));
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Slow_nvme_is_flagged() => Assert.True(SpeedTest.Judge(Nvme, Read(400))!.Slow);

    [Fact]
    public void Normal_nvme_is_not_flagged() => Assert.False(SpeedTest.Judge(Nvme, Read(3000))!.Slow);

    [Fact]
    public void Usb_disks_are_not_compared() =>
        Assert.False(SpeedTest.Judge(Nvme with { Bus = "USB" }, Read(30))!.Slow);

    [Fact]
    public void System_drive_is_tested_in_the_temp_folder_and_others_at_the_root()
    {
        Assert.Equal(@"C:\temp\", SpeedTest.FolderFor('c', "C:", @"C:\temp\"));
        Assert.Equal(@"D:\", SpeedTest.FolderFor('d', "C:", @"C:\temp\"));
    }
}

public sealed class HealthWatchTests
{
    private static DiskSnapshot Disk(HealthLevel level = HealthLevel.Good, int? life = 80, long? realloc = 0, long? pending = 0,
        long? media = 0, int warning = 0) => new("SERIAL1", "Kingston", level, life, realloc, pending, media, warning);

    [Fact]
    public void Nothing_changed_means_no_alert() => Assert.Empty(HealthWatch.Compare([Disk()], [Disk()]));

    [Fact]
    public void Level_going_up_alerts() =>
        Assert.Contains("Kingston", Assert.Single(HealthWatch.Compare([Disk()], [Disk(HealthLevel.Attention)])));

    [Fact]
    public void New_bad_sectors_alert_even_at_the_same_level() =>
        Assert.Single(HealthWatch.Compare([Disk(HealthLevel.Attention, realloc: 3)], [Disk(HealthLevel.Attention, realloc: 9)]));

    [Fact]
    public void Life_crossing_the_low_mark_alerts() =>
        Assert.Single(HealthWatch.Compare([Disk(life: 12)], [Disk(life: 9)]));

    [Fact]
    public void New_critical_warning_bit_alerts() =>
        Assert.Single(HealthWatch.Compare([Disk(warning: 0x02)], [Disk(warning: 0x06)]));

    [Fact]
    public void First_run_stays_quiet_unless_critical()
    {
        Assert.Empty(HealthWatch.Compare([], [Disk(HealthLevel.Attention)]));
        Assert.Single(HealthWatch.Compare([], [Disk(HealthLevel.Critical)]));
    }

    [Fact]
    public void State_survives_a_round_trip()
    {
        using var box = new Sandbox();
        var path = HealthWatch.StatePath(box.App);
        HealthWatch.Save(path, [Disk(HealthLevel.Attention, realloc: 4)]);
        Assert.Equal(Disk(HealthLevel.Attention, realloc: 4), Assert.Single(HealthWatch.Load(path)));
    }

    [Fact]
    public void Broken_state_file_counts_as_no_history()
    {
        using var box = new Sandbox();
        var path = HealthWatch.StatePath(box.App);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{not json");
        Assert.Empty(HealthWatch.Load(path));
    }

    [Fact]
    public void Notification_text_cannot_break_out_of_the_script()
    {
        var script = HealthWatch.NotifyScript("Disk <1>", "it's & \"bad\"");
        Assert.Contains("Disk &lt;1&gt;", script, StringComparison.Ordinal);
        Assert.Contains("it&apos;s &amp; &quot;bad&quot;", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Schedule_runs_the_desktop_app_elevated_only_when_admin()
    {
        var admin = HealthWatch.ScheduleScript(@"C:\Apps\O'Brien\Overtune.exe", elevated: true);
        Assert.Contains(@"-Execute 'C:\Apps\O''Brien\Overtune.exe'", admin, StringComparison.Ordinal);
        Assert.Contains("-RunLevel Highest", admin, StringComparison.Ordinal);
        Assert.Contains("-StartWhenAvailable", admin, StringComparison.Ordinal);
        Assert.Contains("-RunLevel Limited", HealthWatch.ScheduleScript(@"C:\x.exe", elevated: false), StringComparison.Ordinal);
    }

    [Fact]
    public void The_task_from_the_old_name_moves_to_the_new_app_before_the_old_one_is_removed()
    {
        var script = HealthWatch.MoveLegacyScript(@"C:\Apps\Overtune.exe");

        var register = script.IndexOf(@"Register-ScheduledTask -TaskPath '\Overtune\'", StringComparison.Ordinal);
        var unregister = script.IndexOf(@"Unregister-ScheduledTask -TaskPath '\DriveMedic\'", StringComparison.Ordinal);
        Assert.InRange(register, 0, unregister);
        Assert.Contains(@"-Execute 'C:\Apps\Overtune.exe'", script, StringComparison.Ordinal);
        Assert.Contains("-RunLevel $level", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_old_task_nothing_is_moved()
    {
        var runner = new FakeRunner { Respond = (_, _) => new CommandResult(0, "NO-LEGACY\r\n", false) };
        Assert.Null(await new HealthWatch(runner).MoveLegacyTaskAsync(@"C:\x.exe", CancellationToken.None));
        runner.Respond = (_, _) => new CommandResult(0, "MOVED\r\n", false);
        Assert.True(await new HealthWatch(runner).MoveLegacyTaskAsync(@"C:\x.exe", CancellationToken.None));
    }

    [Fact]
    public async Task Schedule_state_is_read_from_markers_not_from_windows_text()
    {
        var runner = new FakeRunner { Respond = (_, _) => new CommandResult(0, "NOT-SCHEDULED\r\n", false) };
        Assert.False(await new HealthWatch(runner).IsScheduledAsync(CancellationToken.None));
        runner.Respond = (_, _) => new CommandResult(0, "SCHEDULED\r\n", false);
        Assert.True(await new HealthWatch(runner).IsScheduledAsync(CancellationToken.None));
        runner.Respond = (_, _) => new CommandResult(1, "", false);
        Assert.Null(await new HealthWatch(runner).IsScheduledAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Script_echoed_by_powershell_progress_is_not_read_as_a_marker()
    {
        // Real output: Windows PowerShell's CLIXML progress record repeats the script text, both markers included.
        const string output = """
            #< CLIXML
            <Objs Version="1.1.0.1"><Obj S="progress" RefId="1"><MS><PR N="Record"><AV>Get-ScheduledTask -TaskPath '\Overtune\' -TaskName 'Disk health' -ErrorAction SilentlyContinue) { 'SCHEDULED' } else { 'NOT-SCHEDULED' }</AV></PR></MS></Obj></Objs>SCHEDULED
            """;
        var runner = new FakeRunner { Respond = (_, _) => new CommandResult(0, output, false) };

        Assert.True(await new HealthWatch(runner).IsScheduledAsync(CancellationToken.None));
    }
}
