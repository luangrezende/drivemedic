using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;
using DriveMedic.Core.Updates;

/// <summary><c>dmedic updates</c>: lists the programs with a newer version in winget and updates them.</summary>
internal static class UpdatesCommand
{
    public static async Task<int> RunAsync(Options options, CancellationToken ct)
    {
        var service = new UpdateService(new CommandRunner());
        IReadOnlyList<AppUpdate> updates;
        try
        {
            updates = await service.ListAsync(ct);
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        IReadOnlyList<AppUpdate> targets;
        if (options.Has("all"))
        {
            targets = updates;
        }
        else if (options.Get("update") is { } ids)
        {
            var wanted = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            targets = [.. updates.Where(u => wanted.Contains(u.Id, StringComparer.OrdinalIgnoreCase))];
            if (targets.Count == 0)
            {
                Console.Error.WriteLine(L.T("None of these programs has an update. Run \"dmedic updates\" to see the ids."));
                return 2;
            }
        }
        else
        {
            List(updates);
            return 0;
        }

        if (targets.Count == 0)
        {
            Console.WriteLine(L.T("Everything up to date."));
            return 0;
        }
        var failed = 0;
        foreach (var target in targets.OrderBy(u => string.Equals(u.Id, UpdateService.WingetPackage, StringComparison.OrdinalIgnoreCase)))
        {
            var result = await service.UpdateAsync(target, ct);
            Console.WriteLine(result.Ok ? L.F("{0}: updated to {1}", target.Name, target.Available) : L.F("{0}: failed ({1})", target.Name, result.Error));
            failed += result.Ok ? 0 : 1;
        }
        return failed > 0 ? 1 : 0;
    }

    private static void List(IReadOnlyList<AppUpdate> updates)
    {
        if (updates.Count == 0)
        {
            Console.WriteLine(L.T("Everything up to date."));
            return;
        }
        var width = Math.Min(40, updates.Max(u => u.Id.Length));
        foreach (var u in updates)
        {
            Console.WriteLine($"  {u.Id.PadRight(width)}  {u.Name}  {u.Version} -> {u.Available}");
        }
        Console.WriteLine();
        Console.WriteLine(L.T("Update with --update id1,id2 or --all."));
    }
}
