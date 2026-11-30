using DriveMedic.Core;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;
using DriveMedic.Core.Tweaks;

/// <summary><c>dmedic tweaks</c>: lists the tweaks, applies them (by id or preset) and undoes them.</summary>
internal static class TweaksCommand
{
    public static async Task<int> RunAsync(Options options, AppPaths app, CancellationToken ct)
    {
        var isAdmin = Elevation.IsAdmin();
        var service = new TweakService(new WindowsRegistry(), new CommandRunner(), TweakService.DefaultJournal(app), isAdmin);
        var all = TweakCatalog.All();

        IReadOnlyList<Tweak> targets;
        bool on;
        if (options.Get("preset") is { } preset)
        {
            if (!TweakCatalog.PresetIds.Contains(preset))
            {
                Console.Error.WriteLine(L.F("Unknown preset: {0}. Use: {1}", preset, string.Join(", ", TweakCatalog.PresetIds)));
                return 2;
            }
            (targets, on) = (TweakCatalog.Preset(all, preset, TweakService.HasBattery()), true);
        }
        else if (options.Get("on") is { } onIds)
        {
            (targets, on) = (Pick(all, onIds), true);
        }
        else if (options.Get("off") is { } offIds)
        {
            (targets, on) = (Pick(all, offIds), false);
        }
        else if (options.Has("undo-all"))
        {
            var changed = service.ChangedByApp();
            (targets, on) = ([.. all.Where(t => changed.Contains(t.Id))], false);
        }
        else
        {
            return await ListAsync(service, all, ct);
        }

        if (targets.Count == 0)
        {
            Console.Error.WriteLine(L.T("No tweak matches. Run \"dmedic tweaks\" to see the ids."));
            return 2;
        }
        if (on && isAdmin)
        {
            Console.Error.WriteLine("  " + L.T("Creating a restore point first..."));
            Console.Error.WriteLine("  " + (await service.CreateRestorePointAsync(ct) ?? L.T("Restore point created.")));
        }
        var failed = 0;
        foreach (var tweak in targets)
        {
            var result = on ? await service.ApplyAsync(tweak, ct) : await service.RevertAsync(tweak, ct);
            Console.WriteLine(result.Ok ? L.F("{0}: ok", tweak.Title) : L.F("{0}: failed ({1})", tweak.Title, result.Error));
            failed += result.Ok ? 0 : 1;
        }
        if (on && targets.Any(t => t.Effect != TweakEffect.Now))
        {
            Console.WriteLine(L.T("Some changes show after you sign out or restart."));
        }
        return failed > 0 ? 1 : 0;
    }

    private static IReadOnlyList<Tweak> Pick(IReadOnlyList<Tweak> all, string ids)
    {
        var wanted = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. all.Where(t => wanted.Contains(t.Id, StringComparer.OrdinalIgnoreCase))];
    }

    private static async Task<int> ListAsync(TweakService service, IReadOnlyList<Tweak> all, CancellationToken ct)
    {
        var statuses = await service.ReadAsync(all, ct);
        foreach (var group in statuses.GroupBy(s => s.Tweak.Category))
        {
            Console.WriteLine();
            Console.WriteLine(TweakCatalog.CategoryTitle(group.Key));
            foreach (var s in group)
            {
                var notes = new[]
                {
                    s.Tweak.Careful ? L.T("trade-off") : null,
                    !s.Available ? L.T("not on this PC") : s.CanChange ? null : L.T("needs administrator"),
                    s.ChangedByApp ? L.T("changed by DriveMedic") : null,
                }.OfType<string>().ToList();
                Console.WriteLine($"  [{(s.IsOn ? L.T("on") : L.T("off")),-3}] {s.Tweak.Id,-28} {s.Tweak.Title}{(notes.Count > 0 ? $" ({string.Join(", ", notes)})" : "")}");
            }
        }
        Console.WriteLine();
        Console.WriteLine(L.F("Presets: {0}", string.Join(", ", TweakCatalog.PresetIds)));
        return 0;
    }
}
