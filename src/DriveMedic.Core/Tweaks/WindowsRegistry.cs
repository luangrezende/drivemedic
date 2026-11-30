using System.Globalization;
using Microsoft.Win32;

namespace DriveMedic.Core.Tweaks;

public sealed class WindowsRegistry : IRegistryStore
{
    private static RegistryKey Root(RegHive hive) => hive == RegHive.CurrentUser ? Registry.CurrentUser : Registry.LocalMachine;

    public RegValue? Get(RegHive hive, string key, string name)
    {
        using var k = Root(hive).OpenSubKey(key);
        if (k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } value)
        {
            return null;
        }
        var kind = k.GetValueKind(name);
        return new RegValue(kind, kind switch
        {
            RegistryValueKind.DWord => ((int)value).ToString(CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => ((long)value).ToString(CultureInfo.InvariantCulture),
            RegistryValueKind.MultiString => string.Join('\0', (string[])value),
            RegistryValueKind.Binary => Convert.ToBase64String((byte[])value),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
        });
    }

    public void Set(RegHive hive, string key, string name, RegValue value)
    {
        using var k = Root(hive).CreateSubKey(key, writable: true);
        object data = value.Kind switch
        {
            RegistryValueKind.DWord => int.Parse(value.Data, CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => long.Parse(value.Data, CultureInfo.InvariantCulture),
            RegistryValueKind.MultiString => value.Data.Split('\0'),
            RegistryValueKind.Binary => Convert.FromBase64String(value.Data),
            _ => value.Data,
        };
        k.SetValue(name, data, value.Kind);
    }

    public void Delete(RegHive hive, string key, string name)
    {
        using var k = Root(hive).OpenSubKey(key, writable: true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }

    public bool KeyExists(RegHive hive, string key)
    {
        using var k = Root(hive).OpenSubKey(key);
        return k is not null;
    }
}
