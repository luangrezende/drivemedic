using DriveMedic.Core;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Tests;

public sealed class DiskInventoryTests
{
    [Fact]
    public void Real_pc_output_with_powershell_noise_gives_the_disk_and_its_volume()
    {
        var disks = DiskInventory.Parse(DiskFixtures.InventoryRealPc);

        var disk = Assert.Single(disks);
        Assert.Equal("KINGSTON SNV2S250G", disk.Model);
        Assert.Equal(DiskKind.Ssd, disk.Kind);
        Assert.Equal("SSD NVMe", disk.KindText);
        Assert.Equal("CRTP3011", disk.Firmware);
        Assert.Null(disk.PowerOnHours);
        var c = Assert.Single(disk.Volumes);
        Assert.Equal('C', c.Letter);
        Assert.Equal(44468826112, c.Free);
    }

    [Fact]
    public void Volumes_go_to_their_own_disk_in_letter_order_and_disks_are_sorted()
    {
        var disks = DiskInventory.Parse(DiskFixtures.InventoryTwoDisks);

        Assert.Equal([0, 1], disks.Select(d => d.Number));
        Assert.Equal(['C'], disks[0].Volumes.Select(v => v.Letter));
        Assert.Equal(['D', 'E'], disks[1].Volumes.Select(v => v.Letter));
        Assert.Equal(DiskKind.Hdd, disks[1].Kind);
    }

    [Fact]
    public void Output_without_json_gives_no_disks() =>
        Assert.Empty(DiskInventory.Parse("Get-PhysicalDisk : Access denied"));
}

public sealed class SmartCtlTests
{
    [Fact]
    public void Nvme_health_log_is_read_with_bytes_written_in_512000_byte_units()
    {
        var s = SmartCtl.Parse(DiskFixtures.SmartNvme)!;

        Assert.True(s.Passed);
        Assert.Equal(4, s.PercentUsed);
        Assert.Equal(100, s.AvailableSpare);
        Assert.Equal(2900, s.PowerOnHours);
        Assert.Equal(57, s.UnsafeShutdowns);
        Assert.Equal(30_000_000L * 512_000, s.BytesWritten);
        Assert.Equal(0, s.RotationRate);
    }

    [Fact]
    public void Sata_ssd_life_comes_from_the_wear_attribute_and_writes_from_lbas()
    {
        var s = SmartCtl.Parse(DiskFixtures.SmartSataSsd)!;

        Assert.Equal(12, s.PercentUsed);
        Assert.Equal(40_000_000_000L * 512, s.BytesWritten);
        Assert.Equal(0, s.Reallocated);
        Assert.Equal(12000, s.PowerOnHours);
    }

    [Fact]
    public void Hdd_bad_sectors_are_read()
    {
        var s = SmartCtl.Parse(DiskFixtures.SmartHddBad)!;

        Assert.Equal(24, s.Reallocated);
        Assert.Equal(3, s.Pending);
        Assert.Equal(35000, s.PowerOnHours);
        Assert.Null(s.PercentUsed);
    }

    [Fact]
    public void Error_output_is_not_smart_data()
    {
        Assert.Null(SmartCtl.Parse("""{"smartctl":{"exit_status":2,"messages":[{"string":"Open failed"}]}}"""));
        Assert.Null(SmartCtl.Parse("not json"));
    }

    [Fact]
    public void Scan_maps_dev_sd_letters_to_windows_disk_numbers()
    {
        var map = SmartCtl.ParseScan(DiskFixtures.ScanNvme);

        Assert.Equal("nvme", map[0]);
        Assert.Equal("sat", map[1]);
        Assert.Equal(26, SmartCtl.DiskNumber("/dev/sdaa"));
        Assert.Equal(3, SmartCtl.DiskNumber("/dev/pd3"));
    }
}

public sealed class HealthAssessorTests
{
    private static PhysicalDiskInfo Ssd(string health = "Healthy", int? temperature = null) =>
        new() { Model = "SSD", Kind = DiskKind.Ssd, Bus = "NVMe", WindowsHealth = health, Temperature = temperature };

    private static PhysicalDiskInfo Hdd() => new() { Model = "HD", Kind = DiskKind.Hdd, Bus = "SATA", WindowsHealth = "Healthy" };

    [Fact]
    public void Healthy_nvme_is_good_with_life_left_and_a_years_estimate()
    {
        var r = HealthAssessor.Assess(Ssd(), SmartCtl.Parse(DiskFixtures.SmartNvme));

        Assert.Equal(HealthLevel.Good, r.Level);
        Assert.Empty(r.Notes);
        Assert.Equal(96, r.LifeLeftPercent);
        // 2,900 h for 4% → 69,600 h for the remaining 96% → ~23.8 years at 8 h/day.
        Assert.InRange(r.YearsLeft!.Value, 23, 25);
    }

    [Fact]
    public void Worn_ssd_with_critical_warning_and_failed_self_test_is_critical()
    {
        var r = HealthAssessor.Assess(Ssd(), SmartCtl.Parse(DiskFixtures.SmartNvmeWorn));

        Assert.Equal(HealthLevel.Critical, r.Level);
        Assert.Equal("At risk: back up now", r.Headline);
        Assert.Contains(r.Notes, n => n.Text.Contains("self-test", StringComparison.Ordinal));
        Assert.Contains(r.Notes, n => n.Text.Contains("read-only", StringComparison.Ordinal));
        Assert.Contains(r.Notes, n => n.Text.Contains("rated life", StringComparison.Ordinal));
        Assert.Equal(0, r.LifeLeftPercent);
    }

    [Fact]
    public void Real_kingston_reading_is_parsed_from_smartctl_7_5()
    {
        var s = SmartCtl.Parse(DiskFixtures.SmartRealPc)!;

        Assert.Equal("KINGSTON SNV2S250G", s.Model);
        Assert.True(s.Passed);
        Assert.Equal(100, s.PercentUsed);
        Assert.Equal(100, s.AvailableSpare);
        Assert.Equal(5615, s.PowerOnHours);
        Assert.Equal(114, s.UnsafeShutdowns);
        Assert.Equal(0, s.MediaErrors);
        Assert.Equal(49_910_664L * 512_000, s.BytesWritten);
    }

    [Fact]
    public void Rated_life_used_up_without_errors_needs_attention_not_panic()
    {
        var windows = DiskInventory.Parse(DiskFixtures.InventoryRealPc)[0];

        var r = HealthAssessor.Assess(windows, SmartCtl.Parse(DiskFixtures.SmartRealPc));

        Assert.Equal(HealthLevel.Attention, r.Level);
        Assert.Equal(0, r.LifeLeftPercent);
        Assert.Contains(r.Notes, n => n.Text.Contains("rated life", StringComparison.Ordinal));
    }

    [Fact]
    public void Ssd_near_end_of_life_needs_attention()
    {
        var r = HealthAssessor.Assess(Ssd(), new SmartData { PercentUsed = 93, Passed = true });

        Assert.Equal(HealthLevel.Attention, r.Level);
    }

    [Fact]
    public void Hdd_with_reallocated_and_pending_sectors_needs_attention()
    {
        var r = HealthAssessor.Assess(Hdd(), SmartCtl.Parse(DiskFixtures.SmartHddBad));

        Assert.Equal(HealthLevel.Attention, r.Level);
        Assert.Equal(2, r.Notes.Count);
    }

    [Fact]
    public void Same_temperature_is_fine_for_ssd_but_hot_for_hdd()
    {
        Assert.Equal(HealthLevel.Good, HealthAssessor.Assess(Ssd(), new SmartData { Temperature = 55, Passed = true }).Level);
        Assert.Equal(HealthLevel.Attention, HealthAssessor.Assess(Hdd(), new SmartData { Temperature = 55, Passed = true, RotationRate = 7200 }).Level);
    }

    [Fact]
    public void Windows_unhealthy_flag_is_critical_even_without_smart() =>
        Assert.Equal(HealthLevel.Critical, HealthAssessor.Assess(Ssd("Unhealthy"), null).Level);

    [Fact]
    public void Without_smart_and_without_windows_status_health_is_unknown() =>
        Assert.Equal(HealthLevel.Unknown, HealthAssessor.Assess(Ssd(""), null).Level);
}

public sealed class VendorToolsTests
{
    [Theory]
    [InlineData("KINGSTON SNV2S250G", "Kingston.SSDManager")]
    [InlineData("SNV2S250G", "Kingston.SSDManager")]
    [InlineData("Samsung SSD 980 1TB", "XPDDT99J9GKB5C")]
    [InlineData("CT1000P3SSD8", "Crucial.StorageExecutive")]
    [InlineData("ST2000DM008-2FR102", "Seagate.SeaTools")]
    [InlineData("INTEL SSDPEKNW512G8", "Solidigm.StorageTool")]
    [InlineData("ADATA SX8200PNP", "ADATA.SSDToolbox")]
    public void Model_name_picks_the_vendor_app(string model, string wingetId) =>
        Assert.Equal(wingetId, VendorTools.For(model)!.WingetId);

    [Fact]
    public void Western_digital_has_no_winget_package_so_it_opens_the_site()
    {
        var tool = VendorTools.For("WDC WDS500G2B0C")!;

        Assert.Null(tool.WingetId);
        Assert.StartsWith("https://", tool.Url, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Generic USB Flash")]
    [InlineData("CT")]
    public void Unknown_vendor_has_no_app(string model) => Assert.Null(VendorTools.For(model));
}

public sealed class OptimizerTests
{
    private static readonly IReadOnlyList<PhysicalDiskInfo> Disks = DiskInventory.Parse(DiskFixtures.InventoryTwoDisks);

    [Fact]
    public void State_reads_trim_schedule_and_the_latest_optimization_of_each_volume()
    {
        var state = Optimizer.ParseState(DiskFixtures.OptimizeStateJson, Disks);

        Assert.True(state.TrimEnabled);
        Assert.True(state.ScheduleEnabled);
        var c = state.Volumes.Single(v => v.Volume.Letter == 'C');
        Assert.Equal(new DateTime(2026, 11, 27, 13, 2, 11, DateTimeKind.Utc), c.LastOptimized);
        Assert.Null(state.Volumes.Single(v => v.Volume.Letter == 'E').LastOptimized);
    }

    [Fact]
    public void Trim_disabled_and_schedule_disabled_are_detected()
    {
        var state = Optimizer.ParseState("""{"Trim":"NTFS DisableDeleteNotify = 1","Task":"Disabled","Events":[]}""", Disks);

        Assert.False(state.TrimEnabled);
        Assert.False(state.ScheduleEnabled);
    }

    [Fact]
    public void Ssd_is_recommended_when_never_or_long_ago_optimized_and_hdd_when_fragmented()
    {
        var c = new VolumeInfo(0, 'C', "", "NTFS", 1, 1, "Healthy");
        Assert.False(new VolumeOptimization(c, DiskKind.Ssd, DateTime.UtcNow.AddDays(-3), null).Recommended);
        Assert.True(new VolumeOptimization(c, DiskKind.Ssd, DateTime.UtcNow.AddDays(-45), null).Recommended);
        Assert.True(new VolumeOptimization(c, DiskKind.Ssd, null, null).Recommended);
        Assert.True(new VolumeOptimization(c, DiskKind.Hdd, DateTime.UtcNow, 18).Recommended);
        Assert.False(new VolumeOptimization(c, DiskKind.Hdd, DateTime.UtcNow.AddDays(-90), 4).Recommended);
    }

    [Theory]
    [InlineData("Post Defragmentation Report:\r\n\tTotal fragmented space\t\t= 7%\r\n", 7)]
    [InlineData("Relat\u00F3rio de an\u00E1lise:\r\n\tEspa\u00E7o fragmentado total\t= 23%\r\n", 23)]
    [InlineData("Access denied", null)]
    public void Fragmentation_is_read_in_english_and_portuguese(string output, int? expected) =>
        Assert.Equal(expected, Optimizer.ParseFragmentation(output));

    [Theory]
    [InlineData("NoErrorsFound", FsCheck.NoErrors)]
    [InlineData("SpotFixNeeded", FsCheck.NeedsSpotFix)]
    [InlineData("FullRepairNeeded", FsCheck.NeedsFullRepair)]
    [InlineData("Repair-Volume : Access denied", FsCheck.Unknown)]
    public void File_system_check_result_is_mapped(string output, FsCheck expected) =>
        Assert.Equal(expected, Optimizer.ParseFsCheck(output));

    [Fact]
    public async Task Optimize_uses_defrag_with_the_media_aware_switch()
    {
        var runner = new FakeRunner();

        await new Optimizer(runner).OptimizeAsync('D', CancellationToken.None);

        Assert.Equal("defrag.exe D: /O /U", Assert.Single(runner.Commands));
    }
}

public sealed class DiskServiceTests
{
    private static FakeRunner PcWithOneNvme(bool smartctlInstalledAfterWinget)
    {
        var runner = new FakeRunner();
        runner.Existing.Add("winget");
        runner.Respond = (exe, args) =>
        {
            if (exe == "powershell.exe" && FakeRunner.Script(args).Contains("Get-PhysicalDisk", StringComparison.Ordinal))
            {
                return new CommandResult(0, DiskFixtures.InventoryRealPc, false);
            }
            if (exe == "winget" && args.Contains(SmartCtl.WingetId, StringComparison.Ordinal) && smartctlInstalledAfterWinget)
            {
                runner.Existing.Add(SmartCtl.InstalledPath);
                return new CommandResult(0, "Successfully installed", false);
            }
            if (exe == SmartCtl.InstalledPath)
            {
                return new CommandResult(0, args.StartsWith("--scan", StringComparison.Ordinal) ? DiskFixtures.ScanNvme : DiskFixtures.SmartNvme, false);
            }
            return null;
        };
        return runner;
    }

    [Fact]
    public async Task Missing_smartctl_is_installed_once_and_then_used()
    {
        var runner = PcWithOneNvme(smartctlInstalledAfterWinget: true);

        var scan = await new DiskService(runner, isAdmin: true).ScanAsync(allowInstall: true, null, CancellationToken.None);

        Assert.Single(runner.Commands, c => c.StartsWith("winget install --id smartmontools.smartmontools", StringComparison.Ordinal));
        Assert.Contains(runner.Commands, c => c.EndsWith("-a -j -d nvme /dev/pd0", StringComparison.Ordinal));
        var disk = Assert.Single(scan.Disks);
        Assert.Equal(2900, disk.Smart!.PowerOnHours);
        Assert.Equal("Kingston.SSDManager", disk.Tool!.WingetId);
        Assert.Null(scan.SmartNote);
    }

    [Fact]
    public async Task Without_admin_nothing_is_installed_and_windows_data_is_shown_with_a_note()
    {
        var runner = PcWithOneNvme(smartctlInstalledAfterWinget: true);

        var scan = await new DiskService(runner, isAdmin: false).ScanAsync(allowInstall: true, null, CancellationToken.None);

        Assert.DoesNotContain(runner.Commands, c => c.StartsWith("winget", StringComparison.Ordinal));
        Assert.Equal(HealthLevel.Good, Assert.Single(scan.Disks).Health.Level);
        Assert.Contains("administrator", scan.SmartNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vendor_app_without_winget_package_is_not_installed()
    {
        var runner = new FakeRunner();
        runner.Existing.Add("winget");

        var problem = await new DiskService(runner, isAdmin: true).InstallAsync(VendorTools.For("WDC WDS500G2B0C")!, CancellationToken.None);

        Assert.NotNull(problem);
        Assert.Empty(runner.Commands);
    }
}

public sealed class SpaceMapTests
{
    [Fact]
    public async Task Folders_are_sorted_by_size_and_loose_files_get_their_own_row()
    {
        using var box = new Sandbox();
        var root = Path.Combine(box.Root, "map");
        box.File(Path.Combine(root, "big", "a.bin"), 5000);
        box.File(Path.Combine(root, "big", "sub", "b.bin"), 3000);
        box.File(Path.Combine(root, "small", "c.bin"), 100);
        box.File(Path.Combine(root, "loose.txt"), 700);
        // Folders are measured in parallel, so progress arrives from several threads.
        var seen = new System.Collections.Concurrent.ConcurrentQueue<string>();

        var entries = await SpaceMap.MeasureAsync(root, TimeSpan.FromSeconds(10), new SyncProgress<SpaceEntry>(e => seen.Enqueue(e.Name)), CancellationToken.None);

        Assert.Equal(["big", "Loose files in this folder", "small"], entries.Select(e => e.Name));
        Assert.Equal(8000, entries[0].Bytes);
        Assert.Equal(2, entries[0].Files);
        Assert.False(entries[1].IsFolder);
        Assert.Equal(3, seen.Count);
    }
}
