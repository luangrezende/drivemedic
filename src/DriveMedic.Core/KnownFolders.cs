namespace DriveMedic.Core;

/// <summary>System and profile folders. Tests replace all of them with a sandbox.</summary>
public sealed record KnownFolders(
    string UserProfile,
    string LocalAppData,
    string RoamingAppData,
    string Temp,
    string Windows,
    string ProgramData,
    string SystemDrive)
{
    public static KnownFolders Real { get; } = new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Path.GetTempPath().TrimEnd('\\'),
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\");

    /// <summary>A sandbox shaped like the real folders, entirely inside <paramref name="root"/>.</summary>
    public static KnownFolders Sandbox(string root) => new(
        Path.Combine(root, "Users", "me"),
        Path.Combine(root, "Users", "me", "AppData", "Local"),
        Path.Combine(root, "Users", "me", "AppData", "Roaming"),
        Path.Combine(root, "Users", "me", "AppData", "Local", "Temp"),
        Path.Combine(root, "Windows"),
        Path.Combine(root, "ProgramData"),
        root);

    // Localized Windows folder names: Downloads is called "Transfer\u00EAncias" on Portuguese Windows.
    private static readonly string[] DownloadsFolderNames = ["Downloads", "Transfer\u00EAncias"];

    public string Downloads
    {
        get
        {
            foreach (var name in DownloadsFolderNames)
            {
                var p = Path.Combine(UserProfile, name);
                if (Directory.Exists(p))
                {
                    return p;
                }
            }
            return Path.Combine(UserProfile, "Downloads");
        }
    }

    public string Desktop => Path.Combine(UserProfile, "Desktop");

    public string Documents => Path.Combine(UserProfile, "Documents");

    public string Pictures => Path.Combine(UserProfile, "Pictures");

    public string Videos => Path.Combine(UserProfile, "Videos");

    public IEnumerable<string> DefaultProjectRoots()
    {
        yield return Path.Combine(SystemDrive, "repos");
        yield return Path.Combine(SystemDrive, "src");
        yield return Path.Combine(SystemDrive, "dev");
        yield return Path.Combine(UserProfile, "source", "repos");
        yield return Path.Combine(UserProfile, "projects");
        yield return Path.Combine(UserProfile, "dev");
        yield return Desktop;
        yield return Documents;
    }

    public string Expand(string template) => template
        .Replace("%USERPROFILE%", UserProfile, StringComparison.OrdinalIgnoreCase)
        .Replace("%LOCALAPPDATA%", LocalAppData, StringComparison.OrdinalIgnoreCase)
        .Replace("%APPDATA%", RoamingAppData, StringComparison.OrdinalIgnoreCase)
        .Replace("%TEMP%", Temp, StringComparison.OrdinalIgnoreCase)
        .Replace("%WINDIR%", Windows, StringComparison.OrdinalIgnoreCase)
        .Replace("%PROGRAMDATA%", ProgramData, StringComparison.OrdinalIgnoreCase);
}
