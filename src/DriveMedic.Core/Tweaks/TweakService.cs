using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DriveMedic.Core.Disks;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Core.Tweaks;

/// <summary>Applies and undoes tweaks. Before the first change to a tweak, the values it touches are saved to
/// <c>tweaks.json</c>, so undo puts back exactly what was there, even after a restart or an update of the app.</summary>
public sealed partial class TweakService(IRegistryStore registry, ICommandRunner runner, string journalPath, bool isAdmin)
{
    public const string HighPerformanceScheme = "8c5e7fda-e8bf-4a96-9a85-cf2a6a8fa2f9";
    public const string BalancedScheme = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string UltimatePerformanceScheme = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultJournal(AppPaths app) => Path.Combine(app.Root, "tweaks.json");

    public async Task<IReadOnlyList<TweakStatus>> ReadAsync(IReadOnlyList<Tweak> tweaks, CancellationToken ct)
    {
        var journal = Load();
        var scheme = tweaks.Any(t => t.PowerPlan) ? await ActiveSchemeAsync(ct).ConfigureAwait(false) : null;
        return [.. tweaks.Select(t =>
        {
            var present = Present(t);
            var available = t.PowerPlan || present.Count > 0;
            return new TweakStatus(t, available && IsOn(t, present, scheme, journal), available && (isAdmin || !t.NeedsAdmin), journal.ContainsKey(t.Id), available);
        })];
    }

    private bool IsOn(Tweak t, IReadOnlyList<RegSetting> present, string? scheme, Dictionary<string, TweakBackup> journal) => t.PowerPlan
        ? scheme is not null && (scheme == t.PowerScheme || (journal.TryGetValue(t.Id, out var b) && b.CreatedPowerScheme == scheme))
        : present.All(s => s.Target.SameAs(registry.Get(s.Hive, s.Key, s.Name) ?? s.Default));

    /// <summary>The settings that can be written on this PC (a <see cref="RegSetting.MustExist"/> key may be missing).</summary>
    private List<RegSetting> Present(Tweak t) => [.. t.Settings.Where(s => !s.MustExist || registry.KeyExists(s.Hive, s.Key))];

    /// <summary>Tweaks this app applied and can undo with the saved values.</summary>
    public IReadOnlyCollection<string> ChangedByApp() => Load().Keys;

    public async Task<TweakResult> ApplyAsync(Tweak tweak, CancellationToken ct)
    {
        if (tweak.NeedsAdmin && !isAdmin)
        {
            return new TweakResult(tweak.Id, false, L.T("Needs administrator rights."));
        }
        var journal = Load();
        var created = false;
        if (!journal.ContainsKey(tweak.Id))
        {
            journal[tweak.Id] = new TweakBackup(tweak.Id, DateTime.UtcNow,
                [.. Present(tweak).Select(s => new SavedValue(s.Hive, s.Key, s.Name, registry.Get(s.Hive, s.Key, s.Name)))])
            {
                PreviousPowerScheme = tweak.PowerPlan ? await ActiveSchemeAsync(ct).ConfigureAwait(false) : null,
            };
            created = true;
            // Saved before anything changes, so a crash halfway can still be undone.
            Save(journal);
        }
        try
        {
            if (tweak.PowerPlan)
            {
                var result = await ApplyPowerPlanAsync(tweak, journal, ct).ConfigureAwait(false);
                if (!result.Ok && created)
                {
                    journal.Remove(tweak.Id);
                    Save(journal);
                }
                return result;
            }
            var present = Present(tweak);
            if (present.Count == 0)
            {
                if (created)
                {
                    journal.Remove(tweak.Id);
                    Save(journal);
                }
                return new TweakResult(tweak.Id, false, L.T("Not on this PC."));
            }
            foreach (var s in present)
            {
                registry.Set(s.Hive, s.Key, s.Name, s.Target);
            }
            return new TweakResult(tweak.Id, true, null);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            if (created)
            {
                Restore(journal[tweak.Id]);
                journal.Remove(tweak.Id);
                Save(journal);
            }
            return new TweakResult(tweak.Id, false, e.Message);
        }
    }

    /// <summary>Puts back the saved values; for a tweak this app did not apply, the Windows defaults.</summary>
    public async Task<TweakResult> RevertAsync(Tweak tweak, CancellationToken ct)
    {
        if (tweak.NeedsAdmin && !isAdmin)
        {
            return new TweakResult(tweak.Id, false, L.T("Needs administrator rights."));
        }
        var journal = Load();
        journal.TryGetValue(tweak.Id, out var backup);
        try
        {
            if (tweak.PowerPlan)
            {
                // Another plan may have been chosen since (another tweak, or the user): then only forget this one.
                var active = await ActiveSchemeAsync(ct).ConfigureAwait(false);
                if (active == tweak.PowerScheme || (active is not null && active == backup?.CreatedPowerScheme))
                {
                    var back = await RunPowerCfgAsync($"/setactive {backup?.PreviousPowerScheme ?? BalancedScheme}", ct).ConfigureAwait(false);
                    if (!back.Ok)
                    {
                        return new TweakResult(tweak.Id, false, L.T("Windows did not switch the power plan."));
                    }
                }
                if (backup?.CreatedPowerScheme is { } copy)
                {
                    await RunPowerCfgAsync($"/delete {copy}", ct).ConfigureAwait(false);
                }
            }
            else if (backup is not null)
            {
                Restore(backup);
            }
            else
            {
                foreach (var s in Present(tweak))
                {
                    Write(s.Hive, s.Key, s.Name, s.Default);
                }
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            return new TweakResult(tweak.Id, false, e.Message);
        }
        if (backup is not null)
        {
            journal.Remove(tweak.Id);
            Save(journal);
        }
        return new TweakResult(tweak.Id, true, null);
    }

    /// <summary>A Windows restore point before the first change. Null when it worked, otherwise why not. Windows
    /// makes at most one a day and only when System Restore is on; the saved values work either way.</summary>
    public async Task<string?> CreateRestorePointAsync(CancellationToken ct)
    {
        if (!isAdmin)
        {
            return L.T("Needs administrator rights.");
        }
        const string script = """
            $ErrorActionPreference = 'Stop'
            try { Checkpoint-Computer -Description 'DriveMedic tweaks' -RestorePointType MODIFY_SETTINGS -WarningAction Stop; 'DM:OK' }
            catch { 'DM:FAIL' }
            """;
        var r = await PowerShell.RunAsync(runner, script, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
        return PowerShell.Lines(r.Output).Any(l => l.Trim() == "DM:OK") ? null
            : L.T("Windows did not create a restore point (System Restore is off, or one was already made today).");
    }

    /// <summary>True when the PC runs on a battery (laptop or tablet).</summary>
    public static bool HasBattery() => GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != 255;

    private async Task<TweakResult> ApplyPowerPlanAsync(Tweak tweak, Dictionary<string, TweakBackup> journal, CancellationToken ct)
    {
        var scheme = tweak.PowerScheme!;
        if ((await RunPowerCfgAsync($"/setactive {scheme}", ct).ConfigureAwait(false)).Ok)
        {
            return new TweakResult(tweak.Id, true, null);
        }
        // Some PCs hide the plan (Modern Standby, and Ultimate Performance everywhere but Workstation editions); a
        // copy of it can still be made and used.
        var copy = await RunPowerCfgAsync($"/duplicatescheme {scheme}", ct).ConfigureAwait(false);
        if (SchemeGuid(copy.Output) is { } guid && (await RunPowerCfgAsync($"/setactive {guid}", ct).ConfigureAwait(false)).Ok)
        {
            journal[tweak.Id] = journal[tweak.Id] with { CreatedPowerScheme = guid };
            Save(journal);
            return new TweakResult(tweak.Id, true, null);
        }
        return new TweakResult(tweak.Id, false, L.T("Windows did not switch the power plan."));
    }

    private async Task<string?> ActiveSchemeAsync(CancellationToken ct)
    {
        var r = await RunPowerCfgAsync("/getactivescheme", ct).ConfigureAwait(false);
        return r.Ok ? SchemeGuid(r.Output) : null;
    }

    private Task<CommandResult> RunPowerCfgAsync(string args, CancellationToken ct) =>
        runner.RunAsync("powercfg.exe", args, TimeSpan.FromSeconds(30), ct);

    /// <summary>The first GUID in powercfg's output (its words are localized, the GUID is not).</summary>
    internal static string? SchemeGuid(string output) =>
        GuidPattern().Match(output) is { Success: true } m ? m.Value.ToLowerInvariant() : null;

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    private void Restore(TweakBackup backup)
    {
        foreach (var v in backup.Values)
        {
            Write(v.Hive, v.Key, v.Name, v.Previous);
        }
    }

    private void Write(RegHive hive, string key, string name, RegValue? value)
    {
        if (value is null)
        {
            registry.Delete(hive, key, name);
        }
        else
        {
            registry.Set(hive, key, name, value);
        }
    }

    private Dictionary<string, TweakBackup> Load()
    {
        try
        {
            return File.Exists(journalPath)
                ? JsonSerializer.Deserialize<Dictionary<string, TweakBackup>>(File.ReadAllText(journalPath), Json) ?? []
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void Save(Dictionary<string, TweakBackup> journal)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        var temp = journalPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(journal, Json));
        File.Move(temp, journalPath, overwrite: true);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SystemPowerStatus status);
}
