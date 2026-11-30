using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core.Localization;

namespace Overtune.Desktop.ViewModels;

/// <summary>The state of a dashboard tile, shown as a coloured dot and title.</summary>
public enum TileLevel
{
    None,
    Good,
    Attention,
    Problem,
}

/// <summary>What a tile shows: a headline, a detail line and its state.</summary>
public sealed record Tile(string Title, string Detail, TileLevel Level)
{
    public bool HasDetail => Detail.Length > 0;

    /// <summary>What a screen reader says after the tile's name: the headline and the detail line.</summary>
    public string Spoken => HasDetail ? $"{Title}. {Detail}" : Title;

    public bool HasLevel => Level != TileLevel.None;

    public bool IsGood => Level == TileLevel.Good;

    public bool IsAttention => Level == TileLevel.Attention;

    public bool IsProblem => Level == TileLevel.Problem;

    /// <summary>Whether the area asks the person to do something.</summary>
    public bool NeedsAttention => Level is TileLevel.Problem or TileLevel.Attention;
}

/// <summary>A row of the dashboard list: the area, its tile, what to do there (only when it needs attention) and the
/// command that opens its page.</summary>
public sealed record Area(string Name, Tile Tile, string Action, IRelayCommand Open)
{
    public bool HasAction => Action.Length > 0;
}

/// <summary>Dashboard page: the live meters, then one row per area (diagnostics, disks, cleanup, tweaks, updates, apps)
/// with its state in a line or two, the most urgent first; each row opens its page. It only reads the other pages'
/// view models and updates when they change.</summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly MainViewModel main;

    public DashboardViewModel(MainViewModel main)
    {
        this.main = main;
        Watch(main, nameof(MainViewModel.DiskTitle), nameof(MainViewModel.DiskLow), nameof(MainViewModel.HasResult),
            nameof(MainViewModel.IsScanning), nameof(MainViewModel.IsCleaning));
        Watch(main.Diagnostics, nameof(DiagnosticsViewModel.IsLoading), nameof(DiagnosticsViewModel.Report), nameof(DiagnosticsViewModel.Note));
        Watch(main.Disks, nameof(DisksViewModel.IsLoading), nameof(DisksViewModel.Error));
        Watch(main.Tweaks, nameof(TweaksViewModel.IsLoading), nameof(TweaksViewModel.ChangedCount), nameof(TweaksViewModel.IsBusy));
        Watch(main.Apps, nameof(AppsViewModel.IsLoading), nameof(AppsViewModel.Error), nameof(AppsViewModel.IsBusy));
        Watch(main.Updates, nameof(UpdatesViewModel.IsLoading), nameof(UpdatesViewModel.Error), nameof(UpdatesViewModel.IsBusy));
        main.Disks.Disks.CollectionChanged += Changed;
        main.Tweaks.Groups.CollectionChanged += Changed;
        main.Apps.Suggested.CollectionChanged += Changed;
        main.Apps.Removed.CollectionChanged += Changed;
        main.Updates.Rows.CollectionChanged += Changed;
        main.Monitor.Spikes.CollectionChanged += Changed;
    }

    public MonitorViewModel Monitor => main.Monitor;

    private void Watch(INotifyPropertyChanged source, params string[] names) =>
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is { } n && names.Contains(n))
            {
                Refresh();
            }
        };

    private void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    /// <summary>Re-reads every tile and the page subtitle, which counts the areas that need attention.</summary>
    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
        main.DashboardChanged();
    }

    // ---------- the list ----------

    /// <summary>Every area, problems first, then attention, then the rest; areas that are fine come last. Ties keep
    /// the sidebar order.</summary>
    public IReadOnlyList<Area> Areas =>
    [
        .. new[]
        {
            new Area(L.T("Diagnostics"), Diagnostics, Diagnostics.IsProblem ? L.T("See problems") : L.T("See warnings"), OpenDiagnosticsCommand),
            new Area(L.T("Disks"), DiskHealth, L.T("See health"), OpenDisksCommand),
            new Area(L.T("Cleanup"), Cleanup, L.T("Free up space"), OpenCleanupCommand),
            new Area(L.T("Tweaks"), Tweaks, "", OpenTweaksCommand),
            new Area(L.T("Updates"), UpdatesTile, L.T("See updates"), OpenUpdatesCommand),
            new Area(L.T("Remove apps"), AppsTile, L.T("See apps"), OpenAppsCommand),
        }
        .Select(a => a.Tile.NeedsAttention ? a : a with { Action = "" })
        .OrderBy(a => Urgency(a.Tile.Level)),
    ];

    private static int Urgency(TileLevel level) => level switch
    {
        TileLevel.Problem => 0,
        TileLevel.Attention => 1,
        TileLevel.None => 2,
        _ => 3,
    };

    /// <summary>The page subtitle: how many areas need attention.</summary>
    public string Headline => Areas.Count(a => a.Tile.NeedsAttention) switch
    {
        0 => L.T("Nothing needs attention. Click an area to open it."),
        1 => L.T("1 area needs attention. It comes first."),
        var n => L.F("{0} areas need attention. The most urgent come first.", n),
    };

    // ---------- diagnostics ----------

    private DiagnosticsViewModel Diag => main.Diagnostics;

    public Tile Diagnostics => Diag.IsLoading ? new(L.T("Checking..."), "", TileLevel.None)
        : Diag.Report is null ? new(Diag.HasNote ? L.T("Could not check") : L.T("Not checked yet"), "", TileLevel.None)
        : new(Diag.Headline, string.Join(" · ",
                Diag.Problems == 1 ? L.T("1 problem") : L.F("{0} problems", Diag.Problems),
                Diag.Warnings == 1 ? L.T("1 warning") : L.F("{0} warnings", Diag.Warnings),
                Diag.Tips == 1 ? L.T("1 tip") : L.F("{0} tips", Diag.Tips)),
            Diag.HasProblems ? TileLevel.Problem : Diag.HasWarningsOnly ? TileLevel.Attention : TileLevel.Good);

    // ---------- disks ----------

    private DisksViewModel Disk => main.Disks;

    /// <summary>The worst disk wins; a disk Windows says nothing about does not count as healthy.</summary>
    public Tile DiskHealth
    {
        get
        {
            if (Disk.Disks.Count == 0)
            {
                var text = Disk.IsLoading ? L.T("Reading the disks...") : Disk.Error is not null ? L.T("Could not read the disks") : L.T("No disks found");
                return new(text, "", TileLevel.None);
            }
            var level = Disk.Disks.Any(d => d.IsCritical) ? TileLevel.Problem
                : Disk.Disks.Any(d => d.IsAttention) ? TileLevel.Attention
                : Disk.Disks.All(d => d.IsGood) ? TileLevel.Good
                : TileLevel.None;
            var title = level switch
            {
                TileLevel.Problem => L.T("A disk is at risk"),
                TileLevel.Attention => L.T("A disk needs attention"),
                TileLevel.Good => L.T("All disks are healthy"),
                _ => L.T("Health not available"),
            };
            return new(title, string.Join(" · ", Disk.Disks.Select(d => d.Title)), level);
        }
    }

    // ---------- monitor ----------

    public string SpikesText => main.Monitor.Spikes.Count == 0
        ? L.T("No spikes recorded")
        : main.Monitor.Spikes.Count == 1 ? L.F("1 spike recorded, on {0}", main.Monitor.Spikes[0].When)
        : L.F("{0} spikes recorded, the last on {1}", main.Monitor.Spikes.Count, main.Monitor.Spikes[0].When);

    // ---------- cleanup ----------

    public Tile Cleanup => new(
        main.IsScanning ? L.T("Analyzing...")
            : main.IsCleaning ? L.T("Cleaning...")
            : main.HasResult ? L.F("{0} can be freed", main.SelectedText)
            : L.T("Not analyzed yet"),
        main.DiskTitle,
        main.DiskLow ? TileLevel.Attention : TileLevel.None);

    // ---------- tweaks ----------

    private IEnumerable<TweakRow> TweakRows => main.Tweaks.Groups.SelectMany(g => g.Rows).Where(r => r.Available);

    public Tile Tweaks => main.Tweaks.IsLoading || main.Tweaks.Groups.Count == 0
        ? new(L.T("Reading the settings..."), "", TileLevel.None)
        : new(L.F("{0} of {1} on", TweakRows.Count(r => r.IsOn), TweakRows.Count()),
            main.Tweaks.ChangedCount switch
            {
                0 => L.T("Nothing changed by Overtune"),
                1 => L.T("1 changed by Overtune"),
                var n => L.F("{0} changed by Overtune", n),
            },
            TileLevel.None);

    // ---------- updates ----------

    private UpdatesViewModel Updates => main.Updates;

    public Tile UpdatesTile => Updates.IsLoading ? new(L.T("Checking for updates..."), "", TileLevel.None)
        : Updates.HasError ? new(L.T("Could not check for updates"), "", TileLevel.None)
        : Updates.Rows.Count switch
        {
            0 => new(L.T("Everything up to date"), "", TileLevel.Good),
            1 => new(L.T("1 update available"), "", TileLevel.Attention),
            var n => new(L.F("{0} updates available", n), "", TileLevel.Attention),
        };

    // ---------- apps ----------

    private AppsViewModel Apps => main.Apps;

    public Tile AppsTile => Apps.IsLoading ? new(L.T("Looking for preinstalled apps..."), "", TileLevel.None)
        : Apps.HasError ? new(L.T("Could not list the apps"), "", TileLevel.None)
        : new(Apps.Suggested.Count switch
        {
            0 => L.T("Nothing to remove"),
            1 => L.T("1 app you may not need"),
            var n => L.F("{0} apps you may not need", n),
        },
            Apps.Removed.Count switch
            {
                0 => "",
                1 => L.T("1 removed by Overtune"),
                var n => L.F("{0} removed by Overtune", n),
            },
            Apps.Suggested.Count > 0 ? TileLevel.Attention : TileLevel.Good);

    // ---------- navigation ----------

    [RelayCommand]
    private void OpenDiagnostics() => main.SelectedNav = main.NavDiagnostics;

    [RelayCommand]
    private void OpenDisks() => main.SelectedNav = main.NavDisks;

    [RelayCommand]
    private void OpenMonitor() => main.SelectedNav = main.NavMonitor;

    [RelayCommand]
    private void OpenCleanup() => main.SelectedNav = main.NavClean;

    [RelayCommand]
    private void OpenTweaks() => main.SelectedNav = main.NavTweaks;

    [RelayCommand]
    private void OpenUpdates() => main.SelectedNav = main.NavUpdates;

    [RelayCommand]
    private void OpenApps() => main.SelectedNav = main.NavApps;
}
