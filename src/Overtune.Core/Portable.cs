namespace Overtune.Core;

/// <summary>Portable (USB) mode: a <see cref="MarkerName"/> file next to the exe keeps everything on the stick.
/// Every path derives from the folder of the exe at runtime, because the drive letter changes between PCs.</summary>
public sealed record PortableLayout(string AppDir)
{
    public const string MarkerName = "portable.txt";

    /// <summary>Null when the marker is not there (normal install).</summary>
    public static PortableLayout? Current { get; } = Detect(AppContext.BaseDirectory);

    public string DataDir => System.IO.Path.Combine(AppDir, "data");

    public string OllamaDir => System.IO.Path.Combine(AppDir, "ollama");

    public string OllamaExe => System.IO.Path.Combine(OllamaDir, "ollama.exe");

    public string ModelsDir => System.IO.Path.Combine(OllamaDir, "models");

    /// <summary>Stands in for the user profile of the bundled Ollama, which writes its identity key there.</summary>
    public string OllamaHome => System.IO.Path.Combine(OllamaDir, "home");

    /// <summary>The S.M.A.R.T. reader shipped on the stick (smartmontools' smartctl.exe), so nothing is installed for it.</summary>
    public string SmartctlExe => System.IO.Path.Combine(AppDir, "smartctl", "smartctl.exe");

    public static PortableLayout? Detect(string? appDir)
    {
        if (string.IsNullOrWhiteSpace(appDir))
        {
            return null;
        }
        var full = System.IO.Path.GetFullPath(appDir);
        return File.Exists(System.IO.Path.Combine(full, MarkerName)) ? new PortableLayout(full.TrimEnd(System.IO.Path.DirectorySeparatorChar)) : null;
    }
}
