using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveMedic.Core;
using DriveMedic.Core.Localization;

namespace DriveMedic.Desktop.ViewModels;

/// <summary>A results category (what a scanner found), with a filter by verdict.</summary>
public sealed partial class GroupViewModel : ObservableObject
{
    private readonly Action changed;
    private int filter;

    public GroupViewModel(FindingGroup group, string iconKey, Action changed)
    {
        Group = group;
        Icon = Icons.Get(iconKey);
        this.changed = changed;
        foreach (var f in group.Findings)
        {
            f.PropertyChanged += OnFindingChanged;
        }
        ApplyFilter();
    }

    public FindingGroup Group { get; }

    public Geometry Icon { get; }

    public string Title => Group.Title;

    public string Description => Group.Description;

    public string? Note => Group.Note;

    public string? Error => Group.Error;

    public bool HasNote => Group.Note is not null;

    public bool HasError => Group.Error is not null;

    public ObservableCollection<Finding> Visible { get; } = [];

    public bool IsEmpty => Group.Findings.Count == 0;

    public bool FilterHidesAll => Group.Findings.Count > 0 && Visible.Count == 0;

    public string SelectedText => Bytes.Format(Group.SelectedBytes);

    public string TotalText => Group.Findings.Count == 0 ? L.T("nothing found") : L.F("of {0} · {1} items", Bytes.Format(Group.TotalBytes), Group.Findings.Count);

    public bool HasSelection => Group.SelectedBytes > 0;

    /// <summary>0 = all, 1 = can go, 2 = you decide, 3 = keep.</summary>
    public int Filter
    {
        get => filter;
        set
        {
            if (SetProperty(ref filter, value))
            {
                ApplyFilter();
            }
        }
    }

    [RelayCommand]
    private void SelectSuggested()
    {
        foreach (var f in Group.Findings)
        {
            f.IsSelected = f.Verdict == Verdict.Discard;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var f in Visible)
        {
            f.IsSelected = true;
        }
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var f in Group.Findings)
        {
            f.IsSelected = false;
        }
    }

    /// <summary>Removes from the list what has already been cleaned.</summary>
    public void Remove(IEnumerable<Finding> done)
    {
        foreach (var f in done.ToList())
        {
            if (Group.Findings.Remove(f))
            {
                f.PropertyChanged -= OnFindingChanged;
            }
        }
        ApplyFilter();
        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void ApplyFilter()
    {
        Visible.Clear();
        foreach (var f in Group.Findings.Where(Matches))
        {
            Visible.Add(f);
        }
        OnPropertyChanged(nameof(FilterHidesAll));
    }

    private bool Matches(Finding f) => filter switch
    {
        1 => f.Verdict == Verdict.Discard,
        2 => f.Verdict == Verdict.Review,
        3 => f.Verdict == Verdict.Keep,
        _ => true,
    };

    private void OnFindingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Finding.IsSelected))
        {
            Refresh();
            changed();
        }
    }
}

public sealed record ScannerOption(string Id, string Title, string Description, Geometry Icon)
{
    public bool IsEnabled { get; set; }
}

public sealed record NavItem(string Title, Geometry Icon);

public sealed partial class HistoryRow(JournalEntry entry) : ObservableObject
{
    [ObservableProperty]
    private bool isChecked;

    public JournalEntry Entry { get; } = entry;

    public string When => Entry.When.ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public string What => Entry.Reason.Length > 0 ? Entry.Reason : Path.GetFileName(Entry.Source);

    public string Where => Entry.Source;

    public string SizeText => Entry.Size > 0 ? Bytes.Format(Entry.Size) : "";

    public string ActionText => Entry.Undone ? L.T("Undone") : Entry.ActionText;

    public bool CanUndo => Entry.CanUndo;
}

/// <summary>Icons from Styles.axaml, by name.</summary>
public static class Icons
{
    public static Geometry Get(string key) =>
        Avalonia.Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is Geometry g
            ? g
            : new StreamGeometry();
}
