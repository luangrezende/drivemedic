using DriveMedic.Core;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;
using DriveMedic.Desktop.ViewModels;

namespace DriveMedic.Tests;

/// <summary>Sample data for the screens: used by the render test and by tools/DriveMedic.Demo (the README GIF).
/// Nothing here comes from the machine that runs it.</summary>
internal static class DemoData
{
    /// <summary>A tidy profile path for the screens (the sandbox path is long and names the real Windows user).</summary>
    public const string Profile = @"C:\Users\me";

    public static readonly SpeedResult Speed = new(3480, 2950, 62.5, 180.2, 15_250, 44_000);

    /// <summary>Fills the Cleanup header and the Disks, Optimize and Space pages. The speed test result is left out
    /// when <paramref name="withSpeed"/> is false so it can be shown running.</summary>
    public static void Fill(MainViewModel vm, bool withSpeed = true)
    {
        // The Cleanup header reads the real system drive; show the sample C: instead (46.6 GB free of 930.4 GB).
        long free = (long)(46.6 * (1L << 30)), total = (long)(930.4 * (1L << 30));
        vm.DiskTitle = L.F("Disk {0} · {1} free", "C:", Bytes.Format(free));
        vm.DiskDetail = L.F("{0} used of {1}", Bytes.Format(total - free), Bytes.Format(total));
        vm.DiskUsedPercent = 100.0 * (total - free) / total;
        vm.DiskLow = true;

        var disks = DiskInventory.Parse(DiskFixtures.InventoryTwoDisks);
        vm.Disks.Show(Disks(disks), alert: false);
        if (withSpeed)
        {
            vm.Disks.Disks[0].ShowSpeed(Speed);
        }
        var optimize = Optimizer.ParseState(DiskFixtures.OptimizeStateJson, disks);
        vm.Optimize.Show(optimize with { Volumes = [.. optimize.Volumes.Select(v => v.Kind == DiskKind.Hdd ? v with { Fragmentation = v.Volume.Letter == 'D' ? 18 : 3 } : v)] },
            new SystemSpaceState(false, [new RestorePointStorage('C', 'C', 9_000_000_000, 9_500_000_000, null, 1_000_000_000_000)]));
        const string longName = "a-very-long-folder-name-to-check-that-the-text-is-trimmed-cleanly-on-screen";
        vm.Space.Show(Profile,
        [
            new SpaceEntry(Path.Combine(Profile, "AppData"), "AppData", 72L << 30, 412_000, true, false),
            new SpaceEntry(Path.Combine(Profile, "Desktop"), "Desktop", 10L << 30, 88_000, true, false),
            new SpaceEntry(Path.Combine(Profile, longName), longName, 7L << 30, 9_000, true, true),
            new SpaceEntry(Profile, L.T("Loose files in this folder"), 200L << 20, 31, false, false),
        ]);
    }

    /// <summary>A healthy SSD (with S.M.A.R.T.) and an HDD with bad sectors, without admin rights.</summary>
    public static DiskScan Disks(IReadOnlyList<PhysicalDiskInfo> disks)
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

    /// <summary>Scan output as the scanners and the AI would produce it (sample data, not localized).</summary>
    public static ScanResult Scan()
    {
        var local = Path.Combine(Profile, "AppData", "Local");
        var result = new ScanResult { AiModel = "qwen2.5:3b", Summary = "You can safely free 31.4 GB, almost all of it caches that programs rebuild on their own. Active projects are left for you to decide." };
        var temp = new FindingGroup("temp", "Temporary files", "Leftovers from installs and programs.");
        temp.Findings.Add(new Finding { Path = Path.Combine(local, "Temp"), Label = "User temporary files", SizeBytes = 2_400_000_000, Reason = "Files that programs left behind.", Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Findings.Add(new Finding { Path = @"C:\Windows\Temp", Label = "Windows temporary files", SizeBytes = 900_000_000, Reason = "Needs administrator rights.", Verdict = Verdict.Review, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Note = "1 item needs the app running as administrator.";
        var dev = new FindingGroup("dev", "Development caches", "Packages downloaded by npm, NuGet, uv...");
        dev.Findings.Add(new Finding { Path = Path.Combine(local, "uv", "cache"), Label = "uv cache", SizeBytes = 21_700_000_000, SizeIsPartial = true, Reason = "uv downloads again whatever it needs.", Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, Action = ActionKind.CleanContents });
        dev.Findings.Add(new Finding { Path = Path.Combine(Profile, ".nuget", "packages"), Label = ".nuget\\packages", SizeBytes = 6_600_000_000, Reason = "Packages your projects use: the next build downloads them again.", Verdict = Verdict.Review, Regenerable = true, Action = ActionKind.CleanContents });
        var dup = new FindingGroup("duplicates", "Duplicate files", "Identical copies.");
        dup.Findings.Add(new Finding { Path = Path.Combine(Profile, "Downloads", "contract (1).pdf"), SizeBytes = 3_200_000, Reason = "Identical copy of Documents\\contract.pdf", Verdict = Verdict.Discard, IsSelected = true });
        dup.Findings.Add(new Finding { Path = Path.Combine(Profile, "Desktop", "logo", "final", "logo.png"), SizeBytes = 800_000, Reason = "Same as logo\\options\\logo.png", Verdict = Verdict.Keep });
        var big = new FindingGroup("big-files", "Big files", "Your largest personal files.");
        result.Groups.AddRange([temp, dev, dup, big]);
        result.Duration = TimeSpan.FromSeconds(42);
        return result;
    }
}
