using System.Text.Json;
using System.Text.Json.Serialization;

namespace Overtune.Core;

/// <summary>Where the app keeps its own data.</summary>
public sealed class AppPaths(string root)
{
    /// <summary>Folders used while the app was called DriveMedic (2.x) and PC Cleaner (before 2.0.0), newest first.</summary>
    public static readonly IReadOnlyList<string> LegacyFolderNames = ["DriveMedic", "PCCleaner"];

    public static AppPaths Default { get; } = Resolve(PortableLayout.Current, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Portable mode keeps the data next to the exe and never reads or migrates anything in the user profile.</summary>
    public static AppPaths Resolve(PortableLayout? portable, string localAppData) =>
        portable is null ? ForUser(localAppData) : new AppPaths(portable.DataDir);

    /// <summary>The data folder under <paramref name="localAppData"/>, moving the newest folder of an old name there
    /// the first time so settings and history carry over. If the move fails, the old folder keeps being used.</summary>
    public static AppPaths ForUser(string localAppData)
    {
        var root = System.IO.Path.Combine(localAppData, "Overtune");
        var legacy = LegacyFolderNames.Select(n => System.IO.Path.Combine(localAppData, n)).FirstOrDefault(Directory.Exists);
        if (!Directory.Exists(root) && legacy is not null)
        {
            try
            {
                Directory.Move(legacy, root);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new AppPaths(legacy);
            }
        }
        return new AppPaths(root);
    }

    public string Root { get; } = root;

    public string Quarantine => System.IO.Path.Combine(Root, "quarantine");

    public string Journal => System.IO.Path.Combine(Root, "journal.jsonl");

    public string SettingsFile => System.IO.Path.Combine(Root, "settings.json");
}

/// <summary>Settings persisted between runs.</summary>
public sealed class Settings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Where personal files go. The Recycle Bin is the default, so a wrong choice can still be undone; caches are
    /// deleted outright whatever this says.
    /// </summary>
    public RemovalMode Mode { get; set; } = RemovalMode.RecycleBin;

    /// <summary>Interface language code ("en", "pt-BR"). Null follows the Windows display language.</summary>
    public string? Language { get; set; }

    public bool UseAi { get; set; } = true;

    public string OllamaUrl { get; set; } = "http://localhost:11434";

    /// <summary>Empty = pick the best installed model automatically.</summary>
    public string Model { get; set; } = "";

    public int InstallerDays { get; set; } = 30;

    /// <summary>A project untouched for longer than this has its build artifacts offered for cleanup.</summary>
    public int InactiveProjectDays { get; set; } = 30;

    public int BigFileMb { get; set; } = 500;

    /// <summary>Roots to search for code projects. Empty = defaults (C:\REPO, source\repos, Desktop...).</summary>
    public List<string> ProjectFolders { get; set; } = [];

    /// <summary>Extra folders for installers, duplicates and big files.</summary>
    public List<string> ExtraFolders { get; set; } = [];

    /// <summary>True: scan ONLY <see cref="ExtraFolders"/>; no system or profile folders.</summary>
    public bool OnlyExtraFolders { get; set; }

    /// <summary>Reopen the app as administrator (UAC) every time it starts.</summary>
    public bool AlwaysAdmin { get; set; }

    public static Settings Load(AppPaths paths)
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
            {
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(paths.SettingsFile), Json) ?? new Settings();
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt settings file must not stop the app from opening: fall back to defaults.
        }
        return new Settings();
    }

    public void Save(AppPaths paths)
    {
        Directory.CreateDirectory(paths.Root);
        var tmp = paths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, paths.SettingsFile, overwrite: true);
    }

    /// <summary>The folders a profile scanner should walk.</summary>
    /// <remarks>With <see cref="OnlyExtraFolders"/>, the extra folders REPLACE the defaults: the scope is explicit
    /// and tests never touch anything real.</remarks>
    public IReadOnlyList<string> Roots(IEnumerable<string> defaults)
    {
        var baseList = OnlyExtraFolders ? ExtraFolders : defaults.Concat(ExtraFolders);
        return Distinct(baseList);
    }

    public IReadOnlyList<string> ProjectRoots(KnownFolders env)
    {
        if (OnlyExtraFolders)
        {
            return Distinct(ExtraFolders);
        }
        return Distinct(ProjectFolders.Count > 0 ? ProjectFolders : env.DefaultProjectRoots());
    }

    private static List<string> Distinct(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }
            var full = System.IO.Path.GetFullPath(raw.Trim());
            if (Directory.Exists(full) && seen.Add(full.TrimEnd('\\')))
            {
                result.Add(full);
            }
        }
        return result;
    }
}
