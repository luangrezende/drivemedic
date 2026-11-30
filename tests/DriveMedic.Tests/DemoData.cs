using DriveMedic.Core;
using DriveMedic.Core.Apps;
using DriveMedic.Core.Diagnostics;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Monitoring;
using DriveMedic.Core.Tweaks;
using DriveMedic.Core.Updates;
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

    /// <summary>Two minutes of readings for the Monitor page: a busy evening with a photo editor, a browser and the
    /// antivirus scanning. Deterministic, so the images do not change between runs.</summary>
    public static IReadOnlyList<SystemSample> MonitorSamples(int count = 120)
    {
        var t0 = new DateTime(2026, 11, 24, 21, 0, 0, DateTimeKind.Utc);
        const long total = 16L << 30;
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            var cpu = 30 + (18 * Math.Sin(i / 5.0)) + (i % 7 == 0 ? 14 : 0);
            var memory = 71 + (2 * Math.Sin(i / 11.0));
            var disk = 6 + (i % 13 < 3 ? 55 : 0) + (4 * Math.Cos(i / 3.0));
            ProcessUsage[] processes =
            [
                new("Photoshop", 1, cpu * 0.55, 3_400_000_000, i % 13 < 3 ? 9_000_000 : 400_000),
                new("chrome", 24, cpu * 0.2, 2_900_000_000, 1_200_000),
                new("MsMpEng", 1, cpu * 0.1, 310_000_000, i % 13 < 3 ? 58_000_000 : 3_000_000),
                new("Teams", 6, 3.2, 1_100_000_000, 0),
                new("explorer", 1, 1.1, 180_000_000, 0),
                new("OneDrive", 1, 0.8, 120_000_000, 2_500_000),
                new("Discord", 5, 0.6, 640_000_000, 0),
                new("svchost", 92, 0.5, 900_000_000, 300_000),
                new("SearchIndexer", 1, 0.2, 60_000_000, 0),
            ];
            return new SystemSample(t0.AddSeconds(i), cpu, memory, disk, (long)(total * memory / 100), total, processes);
        })];
    }

    /// <summary>Spikes recorded on that PC over the last days.</summary>
    public static IReadOnlyList<Spike> Spikes()
    {
        var t = new DateTime(2026, 11, 24, 20, 12, 0, DateTimeKind.Utc);
        return
        [
            new(Resource.Cpu, t, t.AddSeconds(45), 100, "Photoshop", 82),
            new(Resource.Memory, t.AddDays(-1).AddHours(-3), t.AddDays(-1).AddHours(-3).AddMinutes(2), 96, "chrome", 7.4 * (1L << 30)),
            new(Resource.Disk, t.AddDays(-3).AddHours(-11), t.AddDays(-3).AddHours(-11).AddMinutes(4), 100, "MsMpEng", 38_000_000),
        ];
    }

    /// <summary>Fills the Monitor page with the sample readings and spikes.</summary>
    public static void Monitor(MainViewModel vm)
    {
        var samples = MonitorSamples();
        vm.Monitor.Show(samples[^1], samples);
        vm.Monitor.ShowSpikes(Spikes());
    }

    /// <summary>The Tweaks page on a PC without administrator rights: a few tweaks already on, some changed by the app,
    /// and the machine-wide ones locked.</summary>
    public static IReadOnlyList<TweakStatus> Tweaks()
    {
        string[] on = ["game-mode", "show-file-extensions", "advertising-id-off", "startup-delay-off", "menu-delay"];
        string[] byApp = ["advertising-id-off", "startup-delay-off", "menu-delay"];
        return [.. TweakCatalog.All().Select(t => new TweakStatus(t, on.Contains(t.Id), !t.NeedsAdmin, byApp.Contains(t.Id)))];
    }

    /// <summary>The Remove apps page on a typical Windows 11 PC: a few promotions and unused apps, one already removed.</summary>
    public static void Apps(MainViewModel vm)
    {
        string[] ids = ["news", "office-hub", "solitaire", "clipchamp", "games-promo", "copilot", "xbox", "phone-link", "teams", "quick-assist"];
        var catalog = AppCatalog.All();
        var installed = ids.Select(id => catalog.Single(a => a.Id == id))
            .Select(a => new InstalledApp(a, [new AppPackage(a.Patterns[0].Replace("*", "Sample", StringComparison.Ordinal), a.Id + "_8wekyb3d8bbwe")]))
            .ToList();
        var weather = catalog.Single(a => a.Id == "weather");
        vm.Apps.Show(installed, [new RemovedApp(weather.Id, weather.Name, ["Microsoft.BingWeather_8wekyb3d8bbwe"], new DateTime(2026, 11, 28, 15, 0, 0, DateTimeKind.Utc))]);
    }

    /// <summary>The Updates page: a few everyday programs with a newer version in winget.</summary>
    public static IReadOnlyList<AppUpdate> Updates() =>
    [
        new("Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "131.0", "132.0.1", "winget"),
        new("Notepad++ (64-bit x64)", "Notepad++.Notepad++", "8.6.9", "8.7.1", "winget"),
        new("VLC media player", "VideoLAN.VLC", "3.0.20", "3.0.21", "winget"),
        new("Zoom Workplace", "Zoom.Zoom", "6.1.0", "6.2.5", "winget"),
        new("PowerToys (Preview) x64", "Microsoft.PowerToys", "0.85.1", "0.86.0", "winget"),
        new("App Installer", "Microsoft.AppInstaller", "1.23.1911.0", "1.24.25200.0", "winget"),
    ];

    /// <summary>What the Diagnostics page shows on a PC with a few real-world troubles (sample events, localized by the rules).</summary>
    public static DiagnosticReport Diagnostics()
    {
        var last = new DateTime(2026, 11, 24, 21, 40, 0, DateTimeKind.Utc);
        EventRecord At(int daysAgo, string provider, int id, params string[] data) => new(provider, id, last.AddDays(-daysAgo), data);
        var lowMemory = new string[24];
        Array.Fill(lowMemory, "0");
        lowMemory[20] = "chrome.exe";
        lowMemory[23] = "6442450944";
        IReadOnlyList<EventRecord> events =
        [
            At(0, IssueRules.BugCheck, 1001, "0x00000116 (0xffffa50c3b1d4010, 0xfffff8065a1e1234)"),
            At(9, IssueRules.BugCheck, 1001, "0x00000116 (0xffffa50c3b1d4010, 0xfffff8065a1e1234)"),
            At(2, IssueRules.Display, 4101, "nvlddmkm"),
            At(5, IssueRules.Display, 4101, "nvlddmkm"),
            At(1, IssueRules.LowMemory, 2004, lowMemory),
            At(3, IssueRules.LowMemory, 2004, lowMemory),
            .. Enumerable.Range(0, 4).Select(i => At(i * 2, IssueRules.AppError, 1000, "PhotoEditor.exe")),
        ];
        var input = new DiagnosticInput(events,
            [new DeviceProblem("USB Audio Device", "MEDIA", 28)],
            new BatteryCapacity(52_000, 34_800),
            [new DiskHealthFact(L.F("Disk {0} ({1})", 1, "WDC WD10EZEX-08WN4A0"), HealthLevel.Attention, L.F("{0:N0} bad sector(s) already swapped for spares. If the number grows, replace the disk.", 24))],
            new SystemFacts(TimeSpan.FromDays(18), "C:", 120L << 30, 930L << 30));
        return new DiagnosticReport(IssueRules.Analyze(input, 30), 30);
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

    /// <summary>Scan output as the scanners and the AI would produce it on an everyday PC (sample data, not localized).</summary>
    public static ScanResult Scan()
    {
        var local = Path.Combine(Profile, "AppData", "Local");
        var downloads = Path.Combine(Profile, "Downloads");
        var result = new ScanResult { AiModel = "qwen2.5:3b", Summary = "You can safely free about 11 GB: browser caches, temporary files and the Recycle Bin. The disk image and your videos are left for you to decide." };

        var temp = new FindingGroup("temp", "Windows temp files", "Junk that Windows and programs leave behind. Safe to clean.");
        temp.Findings.Add(new Finding { Path = Path.Combine(local, "Temp"), Label = "Your temp files", SizeBytes = 2_400_000_000, Reason = "Files programs created and never cleaned up. Windows recreates whatever it needs.", Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Findings.Add(new Finding { Path = @"C:\Windows\SoftwareDistribution\Download", Label = "Windows Update cache", SizeBytes = 3_100_000_000, Reason = "Installers of updates already applied. It does not undo any update. Needs DriveMedic to be opened as administrator.", Verdict = Verdict.Review, NeedsAdmin = true, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Findings.Add(new Finding { Path = @"C:\Windows\Temp", Label = "Windows temp files", SizeBytes = 900_000_000, Reason = "The system's temporary area. Needs DriveMedic to be opened as administrator.", Verdict = Verdict.Review, NeedsAdmin = true, Regenerable = true, Action = ActionKind.CleanContents });
        temp.Note = "2 items need the app running as administrator.";

        const string cacheReason = "Cache only: the app downloads again whatever it needs. With the app open, part of it stays for next time.";
        var apps = new FindingGroup("apps", "Browser and app cache", "Pages and files stored by browsers and apps. Passwords, history and logins stay.");
        apps.Findings.Add(new Finding { Path = Path.Combine(local, "Spotify"), Label = "Spotify", SizeBytes = 2_200_000_000, Reason = cacheReason, Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, IsDirectory = true, Action = ActionKind.CleanContents });
        apps.Findings.Add(new Finding { Path = Path.Combine(local, "Google", "Chrome", "User Data", "Default"), Label = "Chrome", SizeBytes = 1_800_000_000, Reason = cacheReason, Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, IsDirectory = true, Action = ActionKind.CleanContents });
        apps.Findings.Add(new Finding { Path = Path.Combine(local, "Microsoft", "Edge", "User Data", "Default"), Label = "Edge", SizeBytes = 900_000_000, Reason = cacheReason, Verdict = Verdict.Discard, IsSelected = true, Regenerable = true, IsDirectory = true, Action = ActionKind.CleanContents });

        var system = new FindingGroup("system", "Recycle Bin and Windows", "Recycle Bin, Windows update leftovers and the hibernation file (plus Docker and WSL, if you use them).");
        system.Findings.Add(new Finding { Path = "recycle-bin", Label = "Empty the Recycle Bin", SizeBytes = 4_300_000_000, Reason = "1,284 items you already deleted. Once emptied they cannot be recovered.", Verdict = Verdict.Discard, IsSelected = true, Action = ActionKind.Special, SpecialId = "recycle-bin" });

        var installers = new FindingGroup("installers", "Old installers", "Executables, ISOs and downloaded packages that have already been used.");
        installers.Findings.Add(new Finding { Path = Path.Combine(downloads, "Windows 11 (backup).iso"), SizeBytes = 5_600_000_000, Reason = "A disk image from last year. Keep it only if you still plan to reinstall from it.", Verdict = Verdict.Review, AiScored = true, Modified = new DateTime(2025, 3, 14) });
        installers.Findings.Add(new Finding { Path = Path.Combine(downloads, "PhotoEditor-Setup-2024.exe"), SizeBytes = 420_000_000, Reason = "Installer of a program that is already installed.", Verdict = Verdict.Discard, IsSelected = true, AiScored = true, Modified = new DateTime(2024, 11, 2) });

        var dup = new FindingGroup("duplicates", "Duplicate files", "Identical copies, checked byte by byte. Only the obvious copies (like \u201C(1)\u201D or re-downloads) come selected.");
        dup.Findings.Add(new Finding { Path = Path.Combine(downloads, "rental agreement (1).pdf"), SizeBytes = 3_200_000, Reason = "Identical copy of Documents\rental agreement.pdf", Verdict = Verdict.Discard, IsSelected = true });
        dup.Findings.Add(new Finding { Path = Path.Combine(Profile, "Pictures", "Beach trip", "IMG_2041.jpg"), SizeBytes = 4_100_000, Reason = @"Same as Pictures\Phone backup\IMG_2041.jpg", Verdict = Verdict.Keep });

        var big = new FindingGroup("big-files", "Big files", "The files that take up the most space in your folders. Nothing is selected: you decide.");
        big.Findings.Add(new Finding { Path = Path.Combine(Profile, "Videos", "Family vacation 2025.mp4"), SizeBytes = 3_800_000_000, Reason = "Your own video: keep it, or move it to an external drive.", Verdict = Verdict.Keep, AiScored = true });

        result.Groups.AddRange([temp, apps, system, installers, dup, big]);
        result.Duration = TimeSpan.FromSeconds(38);
        return result;
    }
}
