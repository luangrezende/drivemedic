using Microsoft.Win32;

namespace DriveMedic.Core.Tweaks;

public enum TweakCategory
{
    Games,
    Responsiveness,
    Privacy,
    Windows,
    Services,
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
public sealed record RegSetting(RegHive Hive, string Key, string Name, RegValue Target, RegValue? Default)
{
    /// <summary>Written only when the key already exists (a service's key: creating one would register a broken
    /// service). A missing key is skipped when applying and checking.</summary>
    public bool MustExist { get; init; }
}

/// <summary>A Windows setting the app can turn on and undo. Either registry values or a power plan.</summary>
public sealed record Tweak(string Id, TweakCategory Category, string Title, string Description, TweakEffect Effect, IReadOnlyList<RegSetting> Settings)
{
    /// <summary>Has a trade-off worth reading first; never part of a preset.</summary>
    public bool Careful { get; init; }

    /// <summary>The power plan (scheme GUID) to switch to instead of writing the registry.</summary>
    public string? PowerScheme { get; init; }

    public bool PowerPlan => PowerScheme is not null;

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

    /// <summary>A copy of the power plan the app had to create (some PCs hide the original).</summary>
    public string? CreatedPowerScheme { get; init; }
}

/// <summary><paramref name="Available"/> is false when nothing the tweak changes exists on this PC (for example a
/// service that was removed).</summary>
public sealed record TweakStatus(Tweak Tweak, bool IsOn, bool CanChange, bool ChangedByApp, bool Available = true);

public sealed record TweakResult(string Id, bool Ok, string? Error);

/// <summary>Reads and writes the registry. The real one is <see cref="WindowsRegistry"/>; tests use a dictionary.</summary>
public interface IRegistryStore
{
    RegValue? Get(RegHive hive, string key, string name);

    void Set(RegHive hive, string key, string name, RegValue value);

    void Delete(RegHive hive, string key, string name);

    bool KeyExists(RegHive hive, string key);
}
