using System.Text.Json;
using System.Text.RegularExpressions;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Core.Apps;

public sealed record AppPackage(string Name, string FamilyName);

/// <summary>A catalog app found on this PC, with every package that belongs to it.</summary>
public sealed record InstalledApp(BloatApp App, IReadOnlyList<AppPackage> Packages);

/// <summary>An app this app removed, kept so it can be found again in the Microsoft Store.</summary>
public sealed record RemovedApp(string Id, string Name, IReadOnlyList<string> FamilyNames, DateTime RemovedUtc)
{
    /// <summary>The app's page in the Microsoft Store, where it can be installed again.</summary>
    public string StoreLink => "ms-windows-store://pdp/?PFN=" + FamilyNames.FirstOrDefault();
}

public sealed record AppResult(string Id, bool Ok, string? Error);

/// <summary>Lists and removes the catalog apps with Windows PowerShell's Appx module. Removal is for the current user;
/// as administrator the app is also removed from the Windows image, so new accounts and feature updates do not bring it
/// back. Removed apps are recorded in <c>removed-apps.json</c> with their Store link.</summary>
public sealed partial class AppService(ICommandRunner runner, string journalPath, bool isAdmin)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultJournal(AppPaths app) => Path.Combine(app.Root, "removed-apps.json");

    private const string ListScript = """
        $ErrorActionPreference = 'Stop'
        $p = @(Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable } | ForEach-Object { [pscustomobject]@{ n = $_.Name; f = $_.PackageFamilyName } })
        ConvertTo-Json -InputObject $p -Compress
        """;

    /// <summary>The catalog apps installed for the current user, in catalog order.</summary>
    /// <exception cref="InvalidOperationException">Windows did not return the list.</exception>
    public async Task<IReadOnlyList<InstalledApp>> ListAsync(IReadOnlyList<BloatApp> catalog, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync(runner, ListScript, TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (PowerShell.FirstJsonLine(r.Output) is not { } json)
        {
            throw new InvalidOperationException(L.T("Windows did not return the list of installed apps."));
        }
        var packages = new List<AppPackage>();
        using (var doc = JsonDocument.Parse(json))
        {
            var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
            foreach (var item in items)
            {
                if (item.TryGetProperty("n", out var n) && n.GetString() is { } name && item.TryGetProperty("f", out var f) && f.GetString() is { } family)
                {
                    packages.Add(new AppPackage(name, family));
                }
            }
        }
        return
        [
            .. catalog
                .Select(app => new InstalledApp(app, [.. packages.Where(p => app.Matches(p.Name)).DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)]))
                .Where(a => a.Packages.Count > 0),
        ];
    }

    public async Task<AppResult> RemoveAsync(InstalledApp app, CancellationToken ct)
    {
        var names = app.Packages.Select(p => p.Name).ToList();
        if (names.Count == 0 || !names.All(n => PackageName().IsMatch(n)))
        {
            return new AppResult(app.App.Id, false, L.T("Not on this PC."));
        }
        var list = string.Join(", ", names.Select(n => $"'{n}'"));
        var image = isAdmin
            ? "try { Get-AppxProvisionedPackage -Online | Where-Object DisplayName -eq $n | Remove-AppxProvisionedPackage -Online -ErrorAction Stop | Out-Null } catch { }"
            : "";
        var script = $$"""
            $ok = $true
            foreach ($n in @({{list}})) {
              try { Get-AppxPackage -Name $n | Remove-AppxPackage -ErrorAction Stop } catch { $ok = $false; 'DM:FAIL ' + $_.Exception.Message }
              {{image}}
            }
            if ($ok) { 'DM:OK' }
            """;
        var r = await PowerShell.RunAsync(runner, script, TimeSpan.FromMinutes(5), ct).ConfigureAwait(false);
        var lines = PowerShell.Lines(r.Output).Select(l => l.Trim()).ToList();
        if (!lines.Contains("DM:OK"))
        {
            var why = lines.FirstOrDefault(l => l.StartsWith("DM:FAIL ", StringComparison.Ordinal))?[8..];
            return new AppResult(app.App.Id, false, string.IsNullOrWhiteSpace(why) ? L.T("Windows did not remove the app.") : why);
        }
        var removed = Removed().Where(x => x.Id != app.App.Id).ToList();
        removed.Insert(0, new RemovedApp(app.App.Id, app.App.Name, [.. app.Packages.Select(p => p.FamilyName)], DateTime.UtcNow));
        Save(removed);
        return new AppResult(app.App.Id, true, null);
    }

    /// <summary>Apps this app removed, newest first.</summary>
    public IReadOnlyList<RemovedApp> Removed()
    {
        try
        {
            return File.Exists(journalPath) ? JsonSerializer.Deserialize<List<RemovedApp>>(File.ReadAllText(journalPath), Json) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Drops the record of apps that are installed again.</summary>
    public void Forget(IEnumerable<string> ids)
    {
        var drop = ids.ToHashSet();
        var removed = Removed();
        if (removed.Any(r => drop.Contains(r.Id)))
        {
            Save([.. removed.Where(r => !drop.Contains(r.Id))]);
        }
    }

    /// <summary>Opens the app's page in the Microsoft Store.</summary>
    public void OpenStore(RemovedApp app) => runner.StartDetached("explorer.exe", app.StoreLink);

    private void Save(List<RemovedApp> removed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        var temp = journalPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(removed, Json));
        File.Move(temp, journalPath, overwrite: true);
    }

    /// <summary>Package names are letters, digits, dots, dashes and underscores; anything else never reaches the script.</summary>
    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex PackageName();
}
