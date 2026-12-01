using Overtune.Core.Apps;
using Overtune.Core.Updates;
using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Diagnostics;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;
using Overtune.Core.Monitoring;
using Overtune.Core.Tweaks;

namespace Overtune.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppPaths paths;
    private readonly KnownFolders env;
    private readonly ICommandRunner? runner;
    private readonly bool? adminOverride;
    private CancellationTokenSource? scanCts;

    public MainViewModel(AppPaths paths, KnownFolders env, ICommandRunner? runner = null, bool? isAdmin = null, bool prepareAi = true,
        IRegistryStore? registry = null, Func<ISystemProbe>? probe = null, ReleaseNotesSource? releaseNotes = null)
    {
        this.paths = paths;
        this.env = env;
        this.runner = runner;
        adminOverride = isAdmin;
        IsAdmin = isAdmin ?? Elevation.IsAdmin();
        Settings = Settings.Load(paths);
        NavDashboard = new NavItem(L.T("Dashboard"), Icons.Get("HomeIcon"));
        NavDiagnostics = new NavItem(L.T("Diagnostics"), Icons.Get("GaugeIcon"));
        NavMonitor = new NavItem(L.T("Monitor"), Icons.Get("GraphIcon"));
        NavDiskSection = new NavItem(L.T("Disks"), Icons.Get("DiskIcon"));
        NavDisks = new NavItem(L.T("Health"), Icons.Get("DiskIcon"));
        NavClean = new NavItem(L.T("Cleanup"), Icons.Get("BroomIcon"));
        NavResults = new NavItem(L.T("Results"), Icons.Get("ListIcon"));
        NavOptimize = new NavItem(L.T("Optimize"), Icons.Get("BoltIcon"));
        NavSpace = new NavItem(L.T("Space"), Icons.Get("LayersIcon"));
        NavTweaks = new NavItem(L.T("Tweaks"), Icons.Get("WrenchIcon"));
        NavUpdates = new NavItem(L.T("Updates"), Icons.Get("SyncIcon"));
        NavApps = new NavItem(L.T("Remove apps"), Icons.Get("PackageIcon"));
        NavHistory = new NavItem(L.T("History"), Icons.Get("ClockIcon"));
        NavSettings = new NavItem(L.T("Settings"), Icons.Get("GearIcon"));
        Nav = [NavDashboard, NavDiagnostics, NavMonitor, NavDiskSection, NavTweaks, NavUpdates, NavApps, NavSettings];
        DiskTabs = [NavDisks, NavClean, NavResults, NavOptimize, NavSpace, NavHistory];
        var commands = runner ?? new CommandRunner();
        Disks = new DisksViewModel(commands, IsAdmin, paths, PortableLayout.Current is not null);
        Optimize = new OptimizeViewModel(commands, IsAdmin);
        Space = new SpaceViewModel(commands, env.SystemDrive);
        Tweaks = new TweaksViewModel(new TweakService(registry ?? new WindowsRegistry(), commands, TweakService.DefaultJournal(paths), IsAdmin),
            IsAdmin, TweakService.HasBattery());
        Updates = new UpdatesViewModel(new UpdateService(commands), IsAdmin, releaseNotes);
        Apps = new AppsViewModel(new AppService(commands, AppService.DefaultJournal(paths), IsAdmin), IsAdmin);
        Monitor = new MonitorViewModel(probe ?? (() => new WindowsProbe()), new SpikeLog(SpikeLog.Default(paths)));
        Diagnostics = new DiagnosticsViewModel(commands, IsAdmin, env.SystemDrive,
            (issues, ct) => Advisor.SummarizeIssuesAsync(issues, Settings, commands, env, ct), Go);
        Dashboard = new DashboardViewModel(this);
        selectedNav = NavDashboard;
        selectedSection = NavDashboard;
        Scanners = [.. ScanEngine.AllScanners.Select(s => new ScannerOption(s.Id, s.Title, s.Description, Icons.Get(s.Icon))
        {
            IsEnabled = ScanEngine.DefaultEnabled.Contains(s.Id),
        })];
        LoadSettingsFields();
        RefreshDisk();
        RefreshHistory();
        if (prepareAi)
        {
            StartAiSetup();
            Diagnostics.EnsureLoaded();
            Disks.EnsureLoaded();
            Tweaks.EnsureLoaded();
            Updates.EnsureLoaded();
            Apps.EnsureLoaded();
            // Spikes are recorded for as long as the app is open, not only while the page is visible.
            Monitor.EnsureLoaded();
        }
    }

    public DashboardViewModel Dashboard { get; }

    public DiagnosticsViewModel Diagnostics { get; }

    public MonitorViewModel Monitor { get; }

    public DisksViewModel Disks { get; }

    public OptimizeViewModel Optimize { get; }

    public SpaceViewModel Space { get; }

    public TweaksViewModel Tweaks { get; }

    public UpdatesViewModel Updates { get; }

    public AppsViewModel Apps { get; }

    public Settings Settings { get; }

    public bool IsAdmin { get; }

    public string AdminText => IsAdmin ? L.T("Administrator") : L.T("No administrator");

    public string Version => "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "2.0.0");

    // ---------- navigation ----------

    /// <summary>The sidebar. A section with tabs (Disks) opens the tab used last.</summary>
    public IReadOnlyList<NavItem> Nav { get; }

    /// <summary>The pages inside the Disks section, shown as tabs above the page.</summary>
    public IReadOnlyList<NavItem> DiskTabs { get; }

    public NavItem NavDiskSection { get; }

    public NavItem NavUpdates { get; }

    public NavItem NavApps { get; }

    private readonly Dictionary<NavItem, NavItem> lastTab = [];

    public NavItem NavDashboard { get; }

    public NavItem NavDiagnostics { get; }

    public NavItem NavDisks { get; }

    public NavItem NavClean { get; }

    public NavItem NavResults { get; }

    public NavItem NavOptimize { get; }

    public NavItem NavSpace { get; }

    public NavItem NavTweaks { get; }

    public NavItem NavMonitor { get; }

    public NavItem NavHistory { get; }

    public NavItem NavSettings { get; }

    /// <summary>The page shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboard), nameof(IsDiagnostics), nameof(IsDisks), nameof(IsOverview), nameof(IsResults), nameof(IsOptimize), nameof(IsSpace), nameof(IsTweaks), nameof(IsMonitor),
        nameof(IsUpdates), nameof(IsApps), nameof(IsHistory), nameof(IsSettings), nameof(PageSubtitle), nameof(SelectedTab))]
    private NavItem selectedNav;

    /// <summary>The sidebar item: the page itself, or the section that holds it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle), nameof(Tabs), nameof(HasTabs), nameof(SelectedTab))]
    private NavItem selectedSection;

    public IReadOnlyList<NavItem> Tabs => SelectedSection == NavDiskSection ? DiskTabs : [];

    public bool HasTabs => Tabs.Count > 0;

    /// <summary>Bound to the tab strip; null when the page has no tabs (a null from the strip is ignored).</summary>
    public NavItem? SelectedTab
    {
        get => Tabs.Contains(SelectedNav) ? SelectedNav : null;
        set
        {
            if (value is not null)
            {
                SelectedNav = value;
            }
        }
    }

    private NavItem SectionOf(NavItem page) => DiskTabs.Contains(page) ? NavDiskSection : page;

    partial void OnSelectedSectionChanged(NavItem value)
    {
        var page = value == NavDiskSection ? lastTab.GetValueOrDefault(value, NavDisks) : value;
        if (SelectedNav != page)
        {
            SelectedNav = page;
        }
    }

    public bool IsDashboard => SelectedNav == NavDashboard;

    public bool IsDiagnostics => SelectedNav == NavDiagnostics;

    public bool IsDisks => SelectedNav == NavDisks;

    public bool IsOverview => SelectedNav == NavClean;

    public bool IsResults => SelectedNav == NavResults;

    public bool IsOptimize => SelectedNav == NavOptimize;

    public bool IsSpace => SelectedNav == NavSpace;

    public bool IsTweaks => SelectedNav == NavTweaks;

    public bool IsMonitor => SelectedNav == NavMonitor;

    public bool IsUpdates => SelectedNav == NavUpdates;

    public bool IsApps => SelectedNav == NavApps;

    public bool IsHistory => SelectedNav == NavHistory;

    public bool IsSettings => SelectedNav == NavSettings;

    public string PageTitle => SelectedSection.Title;

    public string PageSubtitle => SelectedNav switch
    {
        _ when IsDashboard => Dashboard.Headline,
        _ when IsDiagnostics => L.T("Errors, crashes and anomalies Windows recorded, and what to do."),
        _ when IsDisks => L.T("Health, free space and firmware of each disk."),
        _ when IsOverview => L.T("See what can be freed and clean it. Nothing is deleted without confirmation."),
        _ when IsResults => L.T("Everything the scan found, by category. Check what to clean."),
        _ when IsOptimize => L.T("TRIM, defragmentation and error checking with the tools built into Windows."),
        _ when IsMonitor => L.T("Processor, memory and disk now, who is using them, and the recorded spikes."),
        _ when IsTweaks => L.T("Windows settings for games, speed and privacy. All can be undone; a restore point comes first."),
        _ when IsSpace => L.T("What takes the most space, folder by folder."),
        _ when IsHistory => L.T("What was cleaned. Quarantined and moved files can be restored."),
        _ when IsUpdates => L.T("Newer versions of your programs, from winget."),
        _ when IsApps => L.T("Preinstalled apps you may not need. Each one can be reinstalled from the Store."),
        _ => L.T("Language, permissions, the local AI and cleanup rules."),
    };

    /// <summary>The dashboard's state changed, and with it the subtitle that counts the areas needing attention.</summary>
    internal void DashboardChanged() => OnPropertyChanged(nameof(PageSubtitle));

    /// <summary>Buttons on the Diagnostics page that lead to another page.</summary>
    private void Go(IssueAction action) => SelectedNav = action switch
    {
        IssueAction.DisksPage => NavDisks,
        IssueAction.OptimizePage => NavOptimize,
        IssueAction.CleanupPage => NavClean,
        _ => SelectedNav,
    };

    partial void OnSelectedNavChanged(NavItem value)
    {
        var section = SectionOf(value);
        if (section != value)
        {
            lastTab[section] = value;
        }
        SelectedSection = section;
        if (value == NavDashboard)
        {
            Tweaks.EnsureLoaded();
            Updates.EnsureLoaded();
            Apps.EnsureLoaded();
            Dashboard.Refresh();
        }
        else if (value == NavDiagnostics)
        {
            Diagnostics.EnsureLoaded();
        }
        else if (value == NavDisks)
        {
            Disks.EnsureLoaded();
        }
        else if (value == NavOptimize)
        {
            Optimize.EnsureLoaded();
        }
        else if (value == NavSpace)
        {
            Space.EnsureLoaded();
        }
        else if (value == NavTweaks)
        {
            Tweaks.EnsureLoaded();
        }
        else if (value == NavMonitor)
        {
            Monitor.EnsureLoaded();
        }
        else if (value == NavUpdates)
        {
            Updates.EnsureLoaded();
        }
        else if (value == NavApps)
        {
            Apps.EnsureLoaded();
        }
    }

    [RelayCommand]
    private void GoToResults() => SelectedNav = NavResults;

    [RelayCommand]
    private void GoToGroup(GroupViewModel? group)
    {
        if (group is not null)
        {
            SelectedGroup = group;
        }
        SelectedNav = NavResults;
    }

    // ---------- disk ----------

    [ObservableProperty]
    private string diskTitle = "";

    [ObservableProperty]
    private string diskDetail = "";

    [ObservableProperty]
    private double diskUsedPercent;

    [ObservableProperty]
    private bool diskLow;

    private void RefreshDisk()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(env.SystemDrive) ?? env.SystemDrive);
            var used = drive.TotalSize - drive.AvailableFreeSpace;
            DiskTitle = L.F("Disk {0} · {1} free", drive.Name.TrimEnd('\\'), Bytes.Format(drive.AvailableFreeSpace));
            DiskDetail = L.F("{0} used of {1}", Bytes.Format(used), Bytes.Format(drive.TotalSize));
            DiskUsedPercent = drive.TotalSize > 0 ? 100.0 * used / drive.TotalSize : 0;
            DiskLow = drive.TotalSize > 0 && drive.AvailableFreeSpace < drive.TotalSize * 0.1;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            DiskTitle = L.T("System disk");
            DiskDetail = L.T("Could not read the free space.");
        }
    }

    // ---------- scan ----------

    public ObservableCollection<ScannerOption> Scanners { get; }

    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsBusy), nameof(ShowEmptyState), nameof(ShowResult))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(CleanCommand))]
    private bool isScanning;

    [ObservableProperty]
    private string scanStatus = "";

    [ObservableProperty]
    private double scanProgress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState), nameof(ShowResult))]
    private bool hasResult;

    [ObservableProperty]
    private string summary = "";

    [ObservableProperty]
    private string aiStatus = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private GroupViewModel? selectedGroup;

    public bool IsIdle => !IsScanning && !IsCleaning;

    public bool IsBusy => IsScanning || IsCleaning;

    public bool ShowEmptyState => !HasResult && !IsBusy;

    public bool ShowResult => HasResult && !IsBusy;

    public long SelectedBytes => Groups.Sum(g => g.Group.SelectedBytes);

    public string SelectedText => Bytes.Format(SelectedBytes);

    public int SelectedCount => Groups.Sum(g => g.Group.SelectedCount);

    public string CleanButtonText => SelectedBytes > 0 ? L.F("Clean {0}", Bytes.Format(SelectedBytes)) : L.T("Clean");

    public string FoundText => L.F("{0} found · {1} items checked", Bytes.Format(Groups.Sum(g => g.Group.TotalBytes)), SelectedCount);

    public bool HasAnythingSelected => SelectedCount > 0;

    private bool CanScan() => !IsScanning && !IsCleaning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        scanCts = new CancellationTokenSource();
        var ct = scanCts.Token;
        IsScanning = true;
        Error = null;
        LastReport = null;
        ScanProgress = 0;
        ScanStatus = L.T("Starting...");
        try
        {
            var ctx = new ScanContext(Settings, env, paths, runner, adminOverride ?? IsAdmin);
            var progress = new SyncProgress<ScanProgress>(p => Ui(() =>
            {
                ScanStatus = p.Message;
                ScanProgress = Math.Max(ScanProgress, p.Fraction * 100);
            }));
            var ids = Scanners.Where(s => s.IsEnabled).Select(s => s.Id).ToList();
            var result = await Task.Run(() => new ScanEngine(ctx).RunAsync(ids, progress, ct), ct);
            ShowScan(result);
        }
        catch (OperationCanceledException)
        {
            ScanStatus = L.T("Scan canceled.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = L.F("The scan failed: {0}", e.Message);
        }
        finally
        {
            IsScanning = false;
            scanCts.Dispose();
            scanCts = null;
        }
    }

    [RelayCommand]
    private void CancelScan() => scanCts?.Cancel();

    internal void ShowScan(ScanResult result)
    {
        Groups.Clear();
        foreach (var g in result.Groups.OrderByDescending(g => g.SelectedBytes).ThenByDescending(g => g.TotalBytes))
        {
            var icon = ScanEngine.AllScanners.FirstOrDefault(s => s.Id == g.ScannerId)?.Icon ?? "FileIcon";
            Groups.Add(new GroupViewModel(g, icon, SelectionChanged));
        }
        SelectedGroup = Groups.FirstOrDefault(g => !g.IsEmpty) ?? Groups.FirstOrDefault();
        Summary = result.Summary;
        AiStatus = result.AiModel is { } model ? L.F("Suggestions reviewed by the local AI ({0}).", model) : result.AiProblem ?? L.T("AI is turned off in settings.");
        HasResult = true;
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(CleanButtonText));
        OnPropertyChanged(nameof(FoundText));
        OnPropertyChanged(nameof(HasAnythingSelected));
        CleanCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private static void OpenLocation(Finding? finding)
    {
        if (finding is null || finding.Action == ActionKind.Special && !File.Exists(finding.Path))
        {
            return;
        }
        var args = File.Exists(finding.Path) ? $"/select,\"{finding.Path}\"" : $"\"{finding.Path}\"";
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = false });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Explorer unavailable: nothing to do
        }
    }

    // ---------- cleanup ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsBusy), nameof(ShowEmptyState), nameof(ShowResult))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(CleanCommand))]
    private bool isCleaning;

    [ObservableProperty]
    private bool isConfirmOpen;

    [ObservableProperty]
    private string confirmTitle = "";

    [ObservableProperty]
    private string confirmRegenerable = "";

    [ObservableProperty]
    private string confirmPersonal = "";

    [ObservableProperty]
    private string confirmSpecial = "";

    [ObservableProperty]
    private bool confirmHasPersonal;

    [ObservableProperty]
    private bool confirmHasSpecial;

    [ObservableProperty]
    private string? confirmWarning;

    [ObservableProperty]
    private string? lastReport;

    [ObservableProperty]
    private bool lastReportHasErrors;

    [ObservableProperty]
    private string? lastReportErrors;

    private bool CanClean() => !IsScanning && !IsCleaning && SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(CanClean))]
    private void Clean()
    {
        var chosen = Groups.SelectMany(g => g.Group.Findings).Where(f => f.IsSelected).ToList();
        var regenerable = chosen.Where(f => f.Regenerable && f.Action != ActionKind.Special).ToList();
        var personal = chosen.Where(f => !f.Regenerable && f.Action is ActionKind.Discard).ToList();
        var moves = chosen.Where(f => f.Action == ActionKind.Move).ToList();
        var special = chosen.Where(f => f.Action == ActionKind.Special).ToList();

        ConfirmTitle = L.F("Clean {0}?", Bytes.Format(chosen.Sum(f => f.SizeBytes)));
        ConfirmRegenerable = regenerable.Count > 0
            ? L.F("Cache and recreatable folders: {0} ({1}), deleted directly. Programs recreate them on their own when needed.",
                regenerable.Count == 1 ? L.T("1 item") : L.F("{0} items", regenerable.Count), Bytes.Format(regenerable.Sum(f => f.SizeBytes)))
            : "";
        ConfirmHasPersonal = personal.Count > 0 || moves.Count > 0;
        var movedText = moves.Count == 1
            ? L.T("1 file will be moved to Downloads subfolders.")
            : L.F("{0} files will be moved to Downloads subfolders.", moves.Count);
        ConfirmPersonal = (personal.Count > 0
                ? L.F("{0} ({1}). Choose the destination:", personal.Count == 1 ? L.T("1 personal file") : L.F("{0} personal files", personal.Count),
                    Bytes.Format(personal.Sum(f => f.SizeBytes)))
                : "")
            + (moves.Count > 0 ? (personal.Count > 0 ? " " : "") + movedText : "");
        ConfirmHasSpecial = special.Count > 0;
        ConfirmSpecial = special.Count > 0 ? L.F("System actions: {0}.", string.Join(", ", special.Select(f => f.DisplayName.ToLowerInvariant()))) : "";
        var blocked = chosen.Count(f => f.NeedsAdmin && !IsAdmin);
        ConfirmWarning = blocked > 0
            ? L.F("{0} items need Overtune to be open as administrator and will fail. Use “Reopen as administrator” in the sidebar.", blocked)
            : special.Any(f => f.SpecialId == SystemActionsScanner.VhdxCompact)
                ? L.T("Compacting a virtual disk shuts down WSL and requires Docker Desktop to be closed.")
                : null;
        IsConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelConfirm() => IsConfirmOpen = false;

    [RelayCommand]
    private async Task ConfirmCleanAsync()
    {
        IsConfirmOpen = false;
        Settings.Mode = (RemovalMode)ModeIndex;
        TrySaveSettings();
        var chosen = Groups.SelectMany(g => g.Group.Findings).Where(f => f.IsSelected).ToList();
        IsCleaning = true;
        ScanProgress = 0;
        ScanStatus = L.T("Cleaning...");
        try
        {
            var ctx = new ScanContext(Settings, env, paths, runner, adminOverride ?? IsAdmin);
            var progress = new SyncProgress<ScanProgress>(p => Ui(() =>
            {
                ScanStatus = p.Message;
                ScanProgress = p.Fraction * 100;
            }));
            var report = await Task.Run(() => new Executor(ctx).RunAsync(chosen, Settings.Mode, progress, CancellationToken.None));
            ShowReport(report);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = L.F("The cleanup stopped: {0}", e.Message);
        }
        finally
        {
            IsCleaning = false;
            RefreshDisk();
            RefreshHistory();
            // Was there no space for the AI? Some may be free now.
            if (!AiReady)
            {
                StartAiSetup();
            }
        }
    }

    internal void ShowReport(ExecutionReport report)
    {
        var ok = report.Items.Where(i => i.Ok).Select(i => i.Finding).ToHashSet();
        foreach (var g in Groups)
        {
            g.Remove(g.Group.Findings.Where(ok.Contains));
        }
        var text = L.F("Done: {0} deleted. The system disk gained {1} free.", Bytes.Format(report.FreedBytes), Bytes.Format(report.FreeGained));
        if (report.ParkedBytes > 0)
        {
            text += " " + L.F("{0} went to {1} and still take up space until emptied.", Bytes.Format(report.ParkedBytes),
                Settings.Mode == RemovalMode.Quarantine ? L.T("quarantine") : L.T("the Recycle Bin"));
        }
        if (report.Moved > 0)
        {
            text += " " + L.F("{0} files organized.", report.Moved);
        }
        LastReport = text;
        var failed = report.Items.Where(i => !i.Ok).ToList();
        LastReportHasErrors = failed.Count > 0;
        LastReportErrors = failed.Count > 0
            ? L.F("{0} items were not cleaned: {1}", failed.Count, string.Join(" · ", failed.Take(4).Select(i => $"{i.Finding.DisplayName}: {i.Message}")))
            : null;
        SelectionChanged();
    }

    // ---------- history ----------

    public ObservableCollection<HistoryRow> History { get; } = [];

    [ObservableProperty]
    private string quarantineText = "";

    [ObservableProperty]
    private bool hasQuarantine;

    [ObservableProperty]
    private string? historyNotice;

    public bool HistoryEmpty => History.Count == 0;

    private void RefreshHistory()
    {
        History.Clear();
        foreach (var e in new Journal(paths).ReadAll().AsEnumerable().Reverse().Take(500))
        {
            History.Add(new HistoryRow(e));
        }
        var q = new Journal(paths).QuarantineBytes();
        HasQuarantine = q > 0;
        QuarantineText = q > 0 ? L.F("Quarantine holds {0}. Empty it when you are sure you do not need anything.", Bytes.Format(q)) : L.T("Quarantine is empty.");
        OnPropertyChanged(nameof(HistoryEmpty));
    }

    [RelayCommand]
    private void UndoSelected()
    {
        var ids = History.Where(h => h.IsChecked && h.CanUndo).Select(h => h.Entry.Id).ToList();
        if (ids.Count == 0)
        {
            HistoryNotice = L.T("Check items marked with ↶ (quarantined or moved) to undo.");
            return;
        }
        var (restored, warnings) = new Journal(paths).Undo(ids);
        HistoryNotice = L.F("{0} items were put back.", restored) + (warnings.Count > 0 ? " " + string.Join(" · ", warnings.Take(3)) : "");
        RefreshHistory();
    }

    [RelayCommand]
    private async Task PurgeQuarantineAsync()
    {
        var freed = await Task.Run(() => new Journal(paths).PurgeQuarantine());
        HistoryNotice = L.F("Quarantine emptied: {0} freed.", Bytes.Format(freed));
        RefreshHistory();
        RefreshDisk();
    }

    // ---------- settings ----------

    /// <summary>0 = delete, 1 = Recycle Bin, 2 = quarantine (same order as the enum).</summary>
    [ObservableProperty]
    private int modeIndex;

    [ObservableProperty]
    private bool useAi;

    [ObservableProperty]
    private string ollamaUrl = "";

    [ObservableProperty]
    private string model = "";

    [ObservableProperty]
    private decimal? installerDays;

    [ObservableProperty]
    private decimal? inactiveProjectDays;

    [ObservableProperty]
    private decimal? bigFileMb;

    [ObservableProperty]
    private string projectFolders = "";

    [ObservableProperty]
    private string extraFolders = "";

    [ObservableProperty]
    private bool onlyExtraFolders;

    /// <summary>Saved as soon as it changes: it applies the next time the app opens.</summary>
    [ObservableProperty]
    private bool alwaysAdmin;

    /// <summary>Portable (USB) mode: nothing may stay behind on the customer's PC, so "always administrator" is off.</summary>
    public bool IsPortable { get; } = PortableLayout.Current is not null;

    public bool AlwaysAdminAvailable => !IsPortable;

    public string AlwaysAdminNote => IsPortable ? L.T("Not available in portable mode: Overtune never changes how it opens on this PC.") : "";

    /// <summary>Portable mode with the Ollama on the stick: the address setting is not used (<see cref="PortableAi.UrlFor(string)"/>).</summary>
    public bool HasBundledAi { get; } = PortableAi.Current?.Bundled is not null;

    public bool OllamaUrlEditable => !HasBundledAi;

    public string OllamaUrlNote => HasBundledAi ? L.T("Portable mode uses the Ollama in the 'ollama' folder next to Overtune.exe, so this address is not used.") : "";

    private bool loadingSettings;

    partial void OnAlwaysAdminChanged(bool value)
    {
        if (loadingSettings)
        {
            return;
        }
        Settings.AlwaysAdmin = value;
        TrySaveSettings();
    }

    [ObservableProperty]
    private string? settingsNotice;

    private void LoadSettingsFields()
    {
        ModeIndex = (int)Settings.Mode;
        UseAi = Settings.UseAi;
        OllamaUrl = Settings.OllamaUrl;
        Model = Settings.Model;
        InstallerDays = Settings.InstallerDays;
        InactiveProjectDays = Settings.InactiveProjectDays;
        BigFileMb = Settings.BigFileMb;
        ProjectFolders = string.Join(Environment.NewLine, Settings.ProjectFolders);
        ExtraFolders = string.Join(Environment.NewLine, Settings.ExtraFolders);
        OnlyExtraFolders = Settings.OnlyExtraFolders;
        loadingSettings = true;
        AlwaysAdmin = Settings.AlwaysAdmin;
        loadingSettings = false;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        Settings.Mode = (RemovalMode)Math.Clamp(ModeIndex, 0, 2);
        Settings.UseAi = UseAi;
        Settings.OllamaUrl = string.IsNullOrWhiteSpace(OllamaUrl) ? "http://localhost:11434" : OllamaUrl.Trim();
        Settings.Model = Model.Trim();
        Settings.InstallerDays = (int)Math.Clamp(InstallerDays ?? 30, 1, 3650);
        Settings.InactiveProjectDays = (int)Math.Clamp(InactiveProjectDays ?? 30, 1, 3650);
        Settings.BigFileMb = (int)Math.Clamp(BigFileMb ?? 500, 10, 1_000_000);
        Settings.ProjectFolders = Lines(ProjectFolders);
        Settings.ExtraFolders = Lines(ExtraFolders);
        Settings.OnlyExtraFolders = OnlyExtraFolders;
        SettingsNotice = TrySaveSettings() ? L.T("Settings saved. They apply from the next scan.") : SettingsNotice;
        if (UseAi && !AiReady)
        {
            StartAiSetup();
        }
    }

    private bool TrySaveSettings()
    {
        try
        {
            Settings.Save(paths);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SettingsNotice = L.F("Could not save: {0}", e.Message);
            return false;
        }
    }

    private static List<string> Lines(string text) =>
        [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();

    private static void Ui(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }
}
