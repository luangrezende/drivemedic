using Overtune.Core;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

/// <summary>health, optimize, speed and space: the "disk tool" side of the command line.</summary>
internal static class DiskCommands
{
    public static async Task<int> HealthAsync(Options options, CancellationToken ct)
    {
        var runner = new CommandRunner();
        var service = new DiskService(runner, Elevation.IsAdmin(), PortableLayout.Current);
        if (options.Has("check"))
        {
            // Same as the scheduled task: compares with the last state and only warns if it got worse.
            var messages = await new HealthWatch(runner).CheckAsync(service, HealthWatch.StatePath(AppPaths.Default), ct);
            Console.WriteLine(messages.Count == 0 ? L.T("Nothing has gotten worse since the last check.") : string.Join(Environment.NewLine, messages));
            return messages.Count > 0 ? 2 : 0;
        }
        var scan = await service.ScanAsync(allowInstall: !options.Has("no-install"), new SyncProgress<string>(m => Console.Error.WriteLine("  " + m)), ct);
        foreach (var s in scan.Disks)
        {
            var d = s.Disk;
            Console.WriteLine();
            Console.WriteLine(L.F("Disk {0}: {1} · {2} · {3} · firmware {4}", d.Number, d.Model, d.KindText, Bytes.Format(d.Size), Or(s.Smart?.Firmware, d.Firmware)));
            Console.WriteLine(L.F("  Health: {0}", s.Health.Headline));
            foreach (var line in Metrics(s))
            {
                Console.WriteLine("  " + line);
            }
            foreach (var n in s.Health.Notes)
            {
                Console.WriteLine($"  [{Level(n.Level)}] {n.Text}");
            }
            foreach (var v in d.Volumes)
            {
                Console.WriteLine(L.F("  {0} {1}: {2} free of {3} ({4:P0} used)", v.Name, v.FileSystem, Bytes.Format(v.Free), Bytes.Format(v.Size), v.UsedFraction));
            }
            Console.WriteLine(s.Tool is { } t
                ? t.WingetId is null ? L.F("  Firmware: update with {0} ({1})", t.Name, t.Url) : L.F("  Firmware: update with {0} (winget {1})", t.Name, t.WingetId)
                : L.T("  Firmware: no known update app for this manufacturer."));
        }
        if (scan.SmartNote is { } note)
        {
            Console.WriteLine();
            Console.WriteLine(note);
        }
        return scan.Disks.Any(s => s.Health.Level == HealthLevel.Critical) ? 2 : 0;
    }

    public static IEnumerable<string> Metrics(DiskStatus s)
    {
        var smart = s.Smart;
        if ((smart?.Temperature ?? s.Disk.Temperature) is { } t)
        {
            yield return L.F("Temperature: {0} °C", t);
        }
        if (s.Health.LifeLeftPercent is { } life)
        {
            var years = s.Health.YearsLeft is { } y ? L.F(" (≈ {0:N0} years at the current rate, {1:N0} h/day)", y, HealthAssessor.HoursPerDay) : "";
            yield return L.F("Life remaining: {0}%{1}", life, years);
        }
        if (smart?.PowerOnHours is { } h)
        {
            yield return L.F("Power-on hours: {0:N0}", h);
        }
        if (smart?.BytesWritten is { } w)
        {
            yield return L.F("Data written: {0}", Bytes.Format(w));
        }
        if (smart?.UnsafeShutdowns is { } u)
        {
            yield return L.F("Unsafe shutdowns: {0:N0}", u);
        }
    }

    public static async Task<int> OptimizeAsync(Options options, CancellationToken ct)
    {
        var runner = new CommandRunner();
        var disks = await DiskInventory.ReadAsync(runner, ct);
        var optimizer = new Optimizer(runner);
        var isAdmin = Elevation.IsAdmin();
        var state = await optimizer.LoadAsync(disks, analyzeHdd: isAdmin, ct);
        Console.WriteLine(L.F("TRIM: {0}", state.TrimEnabled switch { true => L.T("on"), false => L.T("OFF"), _ => L.T("?") }));
        Console.WriteLine(L.F("Windows automatic optimization: {0}", state.ScheduleEnabled switch { true => L.T("enabled"), false => L.T("DISABLED"), _ => L.T("?") }));
        foreach (var v in state.Volumes)
        {
            var when = v.LastOptimized is { } l ? L.F("last optimized {0:d}", l.ToLocalTime()) : L.T("no optimization record");
            var frag = v.Fragmentation is { } f ? L.F(", {0}% fragmented", f) : "";
            Console.WriteLine($"{v.Volume.Name} ({(v.Kind == DiskKind.Hdd ? L.T("HDD") : "SSD")}): {when}{frag}{(v.Recommended ? L.T(" → recommended: ") + v.ActionName : "")}");
        }
        var system = new SystemSpace(runner);
        var space = await system.LoadAsync(ct);
        Console.WriteLine(L.F("Compressed Windows (Compact OS): {0}", space.CompactOs switch { true => L.T("yes"), false => L.T("no → --compact-os frees 2 to 4 GB"), _ => L.T("?") }));
        if (space.RestorePoints.Count == 0)
        {
            Console.WriteLine(L.T("Restore points: no space reserved."));
        }
        foreach (var s in space.RestorePoints)
        {
            var max = s.Max is { } m ? Bytes.Format(m) : L.T("no limit");
            Console.WriteLine(L.F("Restore points on {0}: using {1}, limit {2}", s.Letter, Bytes.Format(s.Used), max)
                + (s.CanLimit ? L.F(" → --limit-restore-points sets a cap of {0}% ({1})", SystemSpace.SuggestedPercent, Bytes.Format(s.SuggestedMax)) : ""));
        }
        if (options.Has("dry-run"))
        {
            return 0;
        }
        if (!isAdmin)
        {
            Console.Error.WriteLine(L.T("Optimize requires administrator."));
            return 1;
        }
        if (state.TrimEnabled == false)
        {
            Report(L.T("Enable TRIM"), await optimizer.EnableTrimAsync(ct));
        }
        if (state.ScheduleEnabled == false)
        {
            Report(L.T("Enable automatic optimization"), await optimizer.EnableScheduleAsync(ct));
        }
        var only = options.Get("letter")?.ToUpperInvariant();
        foreach (var v in state.Volumes.Where(v => only is null ? v.Recommended : only.Contains(v.Volume.Letter)))
        {
            Console.Error.WriteLine($"  {v.ActionName} {v.Volume.Name}...");
            Report($"{v.ActionName} {v.Volume.Name}", await optimizer.OptimizeAsync(v.Volume.Letter, ct));
        }
        if (options.Has("compact-os") && space.CompactOs == false)
        {
            Console.Error.WriteLine(L.T("  Compacting Windows (10 to 20 minutes)..."));
            Report(L.T("Compact Windows"), await system.CompactOsAsync(ct));
        }
        if (options.Has("limit-restore-points"))
        {
            foreach (var s in space.RestorePoints.Where(s => s.CanLimit))
            {
                Report(L.F("Limit restore points on {0}", s.Letter), await system.LimitRestorePointsAsync(s, SystemSpace.SuggestedPercent, ct));
            }
        }
        return 0;
    }

    public static async Task<int> SpeedAsync(Options options, CancellationToken ct)
    {
        var runner = new CommandRunner();
        var disks = await DiskInventory.ReadAsync(runner, ct);
        var letter = options.Get("letter")?.ToUpperInvariant().FirstOrDefault() ?? KnownFolders.Real.SystemDrive[0];
        var disk = disks.FirstOrDefault(d => d.Volumes.Any(v => v.Letter == letter));
        var mb = int.TryParse(options.Get("mb"), out var n) && n > 0 ? n : 1024;
        var folder = SpeedTest.FolderFor(letter, KnownFolders.Real.SystemDrive, Path.GetTempPath());
        Console.WriteLine(L.F("Testing {0}: with a {1:N0} MB temporary file (deleted at the end)...", letter, mb));
        try
        {
            var r = await SpeedTest.RunAsync(folder, SpeedOptions.Default with { FileBytes = (long)mb << 20 },
                new SyncProgress<string>(m => Console.Error.WriteLine("  " + m)), ct);
            Console.WriteLine(L.F("Sequential read:  {0,8:N0} MB/s", r.SeqReadMBps));
            Console.WriteLine(L.F("Sequential write: {0,8:N0} MB/s", r.SeqWriteMBps));
            Console.WriteLine(L.F("Random 4K read:  {0,6:N1} MB/s ({1:N0} IOPS)", r.RandomReadMBps, r.RandomReadIops));
            Console.WriteLine(L.F("Random 4K write: {0,6:N1} MB/s ({1:N0} IOPS)", r.RandomWriteMBps, r.RandomWriteIops));
            if (disk is not null && SpeedTest.Judge(disk, r) is { } verdict)
            {
                Console.WriteLine(verdict.Text);
            }
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Console.Error.WriteLine(L.T("Could not run the test: ") + e.Message);
            return 1;
        }
    }

    public static async Task<int> SpaceAsync(string? folder, CancellationToken ct)
    {
        var root = folder ?? KnownFolders.Real.SystemDrive;
        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine(L.F("Folder not found: {0}", root));
            return 1;
        }
        Console.Error.WriteLine(L.F("  Measuring {0}...", root));
        var entries = await SpaceMap.MeasureAsync(root, TimeSpan.FromSeconds(60), null, ct);
        var total = Math.Max(1, entries.Sum(e => e.Bytes));
        foreach (var e in entries.Take(25))
        {
            Console.WriteLine($"{Bytes.Format(e.Bytes),12} {(double)e.Bytes / total,6:P0}  {e.Name}{(e.Partial ? " (≥)" : "")}");
        }
        return 0;
    }

    private static void Report(string what, CommandResult r) =>
        Console.WriteLine(r.Ok ? L.F("{0}: ok", what) : L.F("{0}: failed ({1})", what, r.Output.Trim().Split('\n').LastOrDefault()?.Trim()));

    private static string Or(string? a, string b) => a is { Length: > 0 } ? a : b;

    private static string Level(HealthLevel l) => l switch
    {
        HealthLevel.Critical => L.T("CRITICAL"),
        HealthLevel.Attention => L.T("attention"),
        _ => L.T("info"),
    };
}
