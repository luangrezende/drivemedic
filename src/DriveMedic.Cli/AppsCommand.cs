using DriveMedic.Core;
using DriveMedic.Core.Apps;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

/// <summary><c>dmedic apps</c>: lists the preinstalled apps found on this PC and removes them by id.</summary>
internal static class AppsCommand
{
    public static async Task<int> RunAsync(Options options, AppPaths app, CancellationToken ct)
    {
        var service = new AppService(new CommandRunner(), AppService.DefaultJournal(app), Elevation.IsAdmin());
        IReadOnlyList<InstalledApp> installed;
        try
        {
            installed = await service.ListAsync(AppCatalog.All(), ct);
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        service.Forget(installed.Select(a => a.App.Id));

        IReadOnlyList<InstalledApp> targets;
        if (options.Has("suggested"))
        {
            targets = [.. installed.Where(a => a.App.Suggested)];
        }
        else if (options.Get("remove") is { } ids)
        {
            var wanted = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            targets = [.. installed.Where(a => wanted.Contains(a.App.Id, StringComparer.OrdinalIgnoreCase))];
            if (targets.Count == 0)
            {
                Console.Error.WriteLine(L.T("None of these apps is on this PC. Run \"dmedic apps\" to see the ids."));
                return 2;
            }
        }
        else
        {
            List(installed, service.Removed());
            return 0;
        }

        if (targets.Count == 0)
        {
            Console.WriteLine(L.T("Nothing to remove."));
            return 0;
        }
        var failed = 0;
        foreach (var target in targets)
        {
            var result = await service.RemoveAsync(target, ct);
            Console.WriteLine(result.Ok ? L.F("{0}: removed", target.App.Name) : L.F("{0}: failed ({1})", target.App.Name, result.Error));
            failed += result.Ok ? 0 : 1;
        }
        return failed > 0 ? 1 : 0;
    }

    private static void List(IReadOnlyList<InstalledApp> installed, IReadOnlyList<RemovedApp> removed)
    {
        if (installed.Count == 0)
        {
            Console.WriteLine(L.T("None of the preinstalled apps DriveMedic knows about is on this PC."));
        }
        foreach (var group in installed.GroupBy(a => a.App.Suggested))
        {
            Console.WriteLine();
            Console.WriteLine(group.Key ? L.T("Usually not needed") : L.T("Used by some people"));
            foreach (var a in group)
            {
                Console.WriteLine($"  {a.App.Id,-16} {a.App.Name}{(a.App.Note is { } note ? " - " + note : "")}");
            }
        }
        if (removed.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine(L.T("Removed by DriveMedic"));
            foreach (var r in removed)
            {
                Console.WriteLine($"  {r.Name,-30} {r.StoreLink}");
            }
        }
        Console.WriteLine();
        Console.WriteLine(L.T("Remove with --remove id1,id2 or --suggested."));
    }
}
