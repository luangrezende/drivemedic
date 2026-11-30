using Microsoft.Win32;

namespace DriveMedic.Core.Tweaks;

public enum TweakCategory
{
    Games,
    Responsiveness,
    Privacy,
    Windows,
}

/// <summary>When a change shows: right away, after signing out, or after a restart.</summary>
public enum TweakEffect
{
    Now,
    SignOut,
    Restart,
}

public enum RegHive
{
    CurrentUser,
    LocalMachine,
}

/// <summary>A registry value as text: DWORD/QWORD in decimal, strings as they are, multi-strings joined by '\0',
/// binary in base64. Text keeps the saved values readable in tweaks.json.</summary>
public sealed record RegValue(RegistryValueKind Kind, string Data)
{
    public static RegValue Dword(int value) => new(RegistryValueKind.DWord, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static RegValue Text(string value) => new(RegistryValueKind.String, value);

    /// <summary>Same data; String and ExpandString count as the same kind.</summary>
    public bool SameAs(RegValue? other) =>
        other is not null && other.Data == Data && Family(other.Kind) == Family(Kind);

    private static RegistryValueKind Family(RegistryValueKind kind) => kind == RegistryValueKind.ExpandString ? RegistryValueKind.String : kind;
}

/// <summary>One value a tweak writes. <paramref name="Default"/> is what Windows has out of the box (null = the
/// value does not exist); it is used to undo a tweak that was not applied by this app.</summary>
public sealed record RegSetting(RegHive Hive, string Key, string Name, RegValue Target, RegValue? Default);

/// <summary>A Windows setting the app can turn on and undo. Either registry values or the power plan.</summary>
public sealed record Tweak(string Id, TweakCategory Category, string Title, string Description, TweakEffect Effect, IReadOnlyList<RegSetting> Settings)
{
    /// <summary>Has a trade-off worth reading first; never part of a preset.</summary>
    public bool Careful { get; init; }

    /// <summary>Switches to the High performance power plan instead of writing the registry.</summary>
    public bool PowerPlan { get; init; }

    /// <summary>Left out of presets on PCs with a battery (costs battery life and heat).</summary>
    public bool AvoidOnBattery { get; init; }

    public IReadOnlyList<string> Presets { get; init; } = [];

    public bool NeedsAdmin => Settings.Any(s => s.Hive == RegHive.LocalMachine);
}

/// <summary>What a value was before the app changed it (null = it did not exist).</summary>
public sealed record SavedValue(RegHive Hive, string Key, string Name, RegValue? Previous);

/// <summary>Everything needed to undo one tweak, saved before it is applied.</summary>
public sealed record TweakBackup(string Id, DateTime AppliedUtc, IReadOnlyList<SavedValue> Values)
{
    public string? PreviousPowerScheme { get; init; }

    /// <summary>A copy of the High performance plan the app had to create (some PCs hide the original).</summary>
    public string? CreatedPowerScheme { get; init; }
}

public sealed record TweakStatus(Tweak Tweak, bool IsOn, bool CanChange, bool ChangedByApp);

public sealed record TweakResult(string Id, bool Ok, string? Error);

/// <summary>Reads and writes the registry. The real one is <see cref="WindowsRegistry"/>; tests use a dictionary.</summary>
public interface IRegistryStore
{
    RegValue? Get(RegHive hive, string key, string name);

    void Set(RegHive hive, string key, string name, RegValue value);

    void Delete(RegHive hive, string key, string name);
}
