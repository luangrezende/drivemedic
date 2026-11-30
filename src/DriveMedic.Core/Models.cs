using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core;

/// <summary>Recommendation for an item. Never acted on unless the user selects it and confirms.</summary>
public enum Verdict
{
    Review,
    Discard,
    Keep,
}

/// <summary>What the executor does with a selected item.</summary>
public enum ActionKind
{
    /// <summary>Discards the path (file or folder) according to the chosen mode.</summary>
    Discard,

    /// <summary>Deletes the CONTENTS of the folders in <see cref="Finding.Targets"/>; the folders themselves stay.</summary>
    CleanContents,

    /// <summary>Deletes the whole folders in <see cref="Finding.Targets"/> (build artifacts).</summary>
    DeleteTargets,

    /// <summary>Moves the file to <see cref="Finding.Destination"/> (organizing Downloads).</summary>
    Move,

    /// <summary>System action (Recycle Bin, Docker, DISM...), identified by <see cref="Finding.SpecialId"/>.</summary>
    Special,
}

/// <summary>Where discarded items go. Regenerable caches ignore the mode and are always deleted.</summary>
public enum RemovalMode
{
    Delete,
    RecycleBin,
    Quarantine,
}

/// <summary>An item found by a scanner and what we suggest doing with it.</summary>
public sealed class Finding : INotifyPropertyChanged
{
    private bool isSelected;
    private Verdict verdict;
    private string reason = "";

    public required string Path { get; init; }

    /// <summary>Name shown on screen; when empty, the file name is used.</summary>
    public string Label { get; init; } = "";

    public long SizeBytes { get; set; }

    /// <summary>True when the size is a lower bound (measuring stopped at the time limit).</summary>
    public bool SizeIsPartial { get; set; }

    public DateTime Modified { get; init; } = DateTime.Now;

    public bool IsDirectory { get; init; }

    public ActionKind Action { get; init; } = ActionKind.Discard;

    public string Category { get; set; } = "";

    public string? Destination { get; init; }

    /// <summary>Target folders of <see cref="ActionKind.CleanContents"/> and <see cref="ActionKind.DeleteTargets"/>.</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>With <see cref="ActionKind.CleanContents"/>, files newer than this stay (they may be in use).</summary>
    public TimeSpan KeepNewerThan { get; init; } = TimeSpan.Zero;

    /// <summary>The owning program recreates it: always deleted outright, whatever the mode.</summary>
    public bool Regenerable { get; init; }

    public string SpecialId { get; init; } = "";

    /// <summary>Needs the app running as administrator.</summary>
    public bool NeedsAdmin { get; init; }

    public bool AiScored { get; set; }

    public string DisplayName => Label.Length > 0 ? Label : System.IO.Path.GetFileName(Path.TrimEnd('\\'));

    public string Extension => IsDirectory ? "" : System.IO.Path.GetExtension(Path).ToLowerInvariant();

    public int DaysUnused => Math.Max(0, (int)(DateTime.Now - Modified).TotalDays);

    /// <summary>"—" when the gain is only known afterwards (disk compaction, DISM).</summary>
    public string SizeText => SizeBytes == 0 && SizeIsPartial ? "—" : (SizeIsPartial ? "≥ " : "") + Bytes.Format(SizeBytes);

    public bool IsSelected
    {
        get => isSelected;
        set => Set(ref isSelected, value);
    }

    public Verdict Verdict
    {
        get => verdict;
        set
        {
            if (Set(ref verdict, value))
            {
                OnPropertyChanged(nameof(VerdictText));
            }
        }
    }

    public string Reason
    {
        get => reason;
        set => Set(ref reason, value);
    }

    public string VerdictText => verdict switch
    {
        Verdict.Discard => L.T("Can go"),
        Verdict.Keep => L.T("Keep"),
        _ => L.T("You decide"),
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Result of one scanner: a block of items the UI shows together.</summary>
public sealed class FindingGroup(string scannerId, string title, string description)
{
    public string ScannerId { get; } = scannerId;

    public string Title { get; } = title;

    public string Description { get; } = description;

    public List<Finding> Findings { get; } = [];

    public string? Error { get; set; }

    /// <summary>Non-fatal warning (e.g. "needs administrator for 2 items").</summary>
    public string? Note { get; set; }

    public long TotalBytes => Findings.Sum(f => f.SizeBytes);

    public long SelectedBytes => Findings.Where(f => f.IsSelected).Sum(f => f.SizeBytes);

    public int SelectedCount => Findings.Count(f => f.IsSelected);
}

public static class Bytes
{
    /// <summary>Formats bytes using the current UI culture.</summary>
    public static string Format(long n)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = n;
        var unit = 0;
        while (Math.Abs(value) >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0
            ? string.Create(CultureInfo.CurrentCulture, $"{n} B")
            : string.Create(CultureInfo.CurrentCulture, $"{value:0.0} {units[unit]}");
    }
}
