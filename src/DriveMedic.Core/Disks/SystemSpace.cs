using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using DriveMedic.Core.Scanning;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Disks;

/// <summary>Space reserved by restore points (shadow copies) on a volume. Max null = no limit.</summary>
public sealed record RestorePointStorage(char Letter, char OnLetter, long Used, long Allocated, long? Max, long VolumeSize)
{
    public long SuggestedMax => VolumeSize * SystemSpace.SuggestedPercent / 100;

    /// <summary>No limit, or a limit above the suggested one (with 5% slack so a small difference is not pushed).</summary>
    public bool CanLimit => VolumeSize > 0 && (Max is null || Max > SuggestedMax * 105 / 100);
}

public sealed record SystemSpaceState(bool? CompactOs, IReadOnlyList<RestorePointStorage> RestorePoints);

/// <summary>Space Windows itself takes: Compact OS and the restore point ceiling.
/// Reads independently of the language: WOF on system files and CIM (Win32_ShadowStorage), never command text.</summary>
public sealed partial class SystemSpace(ICommandRunner runner)
{
    public const int SuggestedPercent = 5;

    private const uint WofProviderFile = 2;

    /// <summary>Files that Compact OS always compresses. A small sample: reading is instant.</summary>
    private static readonly string[] Sample =
    [
        @"System32\notepad.exe", @"System32\cmd.exe", @"System32\kernel32.dll", @"System32\user32.dll", @"System32\shell32.dll",
        @"System32\ntdll.dll", @"System32\svchost.exe", @"System32\taskmgr.exe", @"System32\win32k.sys", @"explorer.exe",
    ];

    private const string ShadowScript = """
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        $ProgressPreference = 'SilentlyContinue'
        $ErrorActionPreference = 'SilentlyContinue'
        $vols = @{}
        Get-CimInstance Win32_Volume | ForEach-Object { $vols[$_.DeviceID] = $_ }
        $rows = @(Get-CimInstance Win32_ShadowStorage | ForEach-Object {
          $v = $vols[$_.Volume.DeviceID]; $d = $vols[$_.DiffVolume.DeviceID]
          [pscustomobject]@{ Letter = [string]$v.DriveLetter; On = [string]$d.DriveLetter; Size = [string]$v.Capacity
            Used = [string]$_.UsedSpace; Allocated = [string]$_.AllocatedSpace; Max = [string]$_.MaxSpace } })
        ConvertTo-Json -InputObject $rows -Compress
        """;

    public async Task<SystemSpaceState> LoadAsync(CancellationToken ct)
    {
        var compact = IsCompactOs(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var r = await PowerShell.RunAsync(runner, ShadowScript, TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
        return new SystemSpaceState(compact, ParseRestorePoints(r.Output));
    }

    /// <summary>true/false by the majority of the sample; null if WOF did not answer for enough files.</summary>
    public static bool? IsCompactOs(string windowsDir) =>
        Decide(Sample.Select(f => IsWofCompressed(Path.Combine(windowsDir, f))));

    internal static bool? Decide(IEnumerable<bool?> samples)
    {
        var known = samples.Where(s => s is not null).Select(s => s!.Value).ToList();
        return known.Count < 3 ? null : known.Count(c => c) * 2 > known.Count;
    }

    private static bool? IsWofCompressed(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            uint length = 0;
            var hr = WofIsExternalFile(path, out var external, out var provider, IntPtr.Zero, ref length);
            return hr == 0 ? external && provider == WofProviderFile : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public static IReadOnlyList<RestorePointStorage> ParseRestorePoints(string output)
    {
        if (PowerShell.FirstJsonLine(output) is not { } json)
        {
            return [];
        }
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var rows = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList()
            : root.ValueKind == JsonValueKind.Object ? [root] : [];
        var list = new List<RestorePointStorage>();
        foreach (var row in rows)
        {
            var letter = Letter(row, "Letter");
            if (letter is null)
            {
                continue;
            }
            var max = Number(row, "Max");
            list.Add(new RestorePointStorage(letter.Value, Letter(row, "On") ?? letter.Value,
                Number(row, "Used") ?? 0, Number(row, "Allocated") ?? 0,
                max is null or < 0 ? null : max, Number(row, "Size") ?? 0));
        }
        return [.. list.OrderBy(s => s.Letter)];
    }

    /// <summary>Compresses the Windows files (2 to 4 GB). Needs administrator and takes 10 to 20 minutes.</summary>
    public Task<CommandResult> CompactOsAsync(CancellationToken ct) =>
        runner.RunAsync("compact.exe", "/CompactOs:always", TimeSpan.FromHours(2), ct);

    /// <summary>Ceiling as a % of the volume. If usage goes over it, Windows deletes the oldest points.</summary>
    public Task<CommandResult> LimitRestorePointsAsync(RestorePointStorage s, int percent, CancellationToken ct) =>
        runner.RunAsync("vssadmin.exe", $"Resize ShadowStorage /For={s.Letter}: /On={s.OnLetter}: /MaxSize={percent}%",
            TimeSpan.FromMinutes(5), ct);

    private static char? Letter(JsonElement row, string name) =>
        row.TryGetProperty(name, out var v) && v.GetString() is { Length: >= 1 } s && char.IsLetter(s[0]) ? char.ToUpperInvariant(s[0]) : null;

    /// <summary>Numbers come as text: an unlimited MaxSpace is 2^64-1, which fits neither a long nor an exact double.</summary>
    private static long? Number(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var v) || v.GetString() is not { Length: > 0 } s
            || !ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return null;
        }
        return n > long.MaxValue ? -1 : (long)n;
    }

    [LibraryImport("wofutil.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WofIsExternalFile(string filePath, [MarshalAs(UnmanagedType.Bool)] out bool isExternalFile,
        out uint provider, IntPtr externalFileInfo, ref uint bufferLength);
}
