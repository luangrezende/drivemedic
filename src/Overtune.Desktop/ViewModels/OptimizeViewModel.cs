using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Desktop.ViewModels;

/// <summary>Optimize page: TRIM/defragmentation per volume, Windows tweaks and file system checks.</summary>
public sealed partial class OptimizeViewModel(ICommandRunner runner, bool isAdmin) : ObservableObject
{
    private readonly Optimizer optimizer = new(runner);
    private readonly SystemSpace system = new(runner);
    private bool loaded;

    public ObservableCollection<VolumeOptimizeRow> Volumes { get; } = [];

    public ObservableCollection<RestorePointRow> RestorePoints { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompactText), nameof(CompactOk), nameof(CompactOff))]
    [NotifyCanExecuteChangedFor(nameof(CompactCommand))]
    private bool? compactOs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompactText))]
    [NotifyCanExecuteChangedFor(nameof(CompactCommand))]
    private bool compactBusy;

    public bool CompactOk => CompactOs == true;

    public bool CompactOff => CompactOs == false;

    public string CompactText => CompactBusy ? L.T("Compacting Windows... (10 to 20 minutes; you can keep using the PC)")
        : CompactOs switch
        {
            true => L.T("Windows is compacted: system files already take up less space."),
            false => L.T("Compresses system files to free 2 to 4 GB. Takes 10 to 20 minutes; safe."),
            _ => L.T("Could not tell whether Windows is compacted."),
        };

    public bool NoRestorePoints => RestorePoints.Count == 0;

    private bool CanCompact => isAdmin && CompactOs == false && !CompactBusy;

    [RelayCommand(CanExecute = nameof(CanCompact))]
    private async Task CompactAsync()
    {
        CompactBusy = true;
        try
        {
            var r = await Task.Run(() => system.CompactOsAsync(CancellationToken.None));
            ActionStatus = r.Ok ? L.T("Windows compacted.") : L.F("Could not compact Windows: {0}", LastLine(r.Output));
            if (r.Ok)
            {
                CompactOs = true;
            }
        }
        finally
        {
            CompactBusy = false;
        }
    }

    internal static string LastLine(string output) =>
        output.Trim().Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? L.T("unknown error");

    public bool IsAdmin => isAdmin;

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();

    public bool NeedsAdmin => !isAdmin;

    /// <summary>Why the buttons are off without administrator rights: shown as a tip and read by screen readers.</summary>
    public string? AdminReason => isAdmin ? null : L.T("Needs administrator rights.");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    private bool isLoading;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrimText), nameof(TrimOk), nameof(TrimOff))]
    private bool? trimEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScheduleText), nameof(ScheduleOk), nameof(ScheduleOff))]
    private bool? scheduleEnabled;

    [ObservableProperty]
    private string? actionStatus;

    public bool ShowContent => !IsLoading && Volumes.Count > 0;

    public bool TrimOk => TrimEnabled == true;

    public bool TrimOff => TrimEnabled == false;

    public string TrimText => TrimEnabled switch
    {
        true => L.T("TRIM is on: the SSD knows what was deleted and stays fast."),
        false => L.T("TRIM is off: the SSD gets slower and wears out faster over time."),
        _ => L.T("Could not tell whether TRIM is on."),
    };

    public bool ScheduleOk => ScheduleEnabled == true;

    public bool ScheduleOff => ScheduleEnabled == false;

    public string ScheduleText => ScheduleEnabled switch
    {
        true => L.T("Windows automatic optimization is on (weekly)."),
        false => L.T("Windows automatic optimization is off."),
        _ => L.T("Could not check Windows automatic optimization."),
    };

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadAsync();
        }
    }

    [RelayCommand]
    private Task Refresh() => LoadAsync();

    private async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }
        IsLoading = true;
        Error = null;
        try
        {
            var (state, space) = await Task.Run(async () =>
            {
                var disks = await DiskInventory.ReadAsync(runner, CancellationToken.None).ConfigureAwait(false);
                var spaceTask = system.LoadAsync(CancellationToken.None);
                var opt = await optimizer.LoadAsync(disks, analyzeHdd: isAdmin, CancellationToken.None).ConfigureAwait(false);
                return (opt, await spaceTask.ConfigureAwait(false));
            });
            Show(state, space);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Text.Json.JsonException)
        {
            Error = L.F("Could not read the disk state: {0}", e.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void Show(OptimizeState state, SystemSpaceState? space = null)
    {
        loaded = true;
        TrimEnabled = state.TrimEnabled;
        ScheduleEnabled = state.ScheduleEnabled;
        Volumes.Clear();
        foreach (var v in state.Volumes)
        {
            Volumes.Add(new VolumeOptimizeRow(v, optimizer, isAdmin));
        }
        CompactOs = space?.CompactOs;
        RestorePoints.Clear();
        foreach (var s in space?.RestorePoints ?? [])
        {
            RestorePoints.Add(new RestorePointRow(s, system, isAdmin));
        }
        OnPropertyChanged(nameof(ShowContent));
        OnPropertyChanged(nameof(NoRestorePoints));
    }

    [RelayCommand]
    private async Task FixTrimAsync()
    {
        var r = await Task.Run(() => optimizer.EnableTrimAsync(CancellationToken.None));
        ActionStatus = r.Ok ? L.T("TRIM turned on.") : L.F("Could not turn TRIM on: {0}", r.Output.Trim());
        if (r.Ok)
        {
            TrimEnabled = true;
        }
    }

    [RelayCommand]
    private async Task FixScheduleAsync()
    {
        var r = await Task.Run(() => optimizer.EnableScheduleAsync(CancellationToken.None));
        ActionStatus = r.Ok ? L.T("Automatic optimization turned on.") : L.F("Could not turn automatic optimization on: {0}", r.Output.Trim());
        if (r.Ok)
        {
            ScheduleEnabled = true;
        }
    }

    [RelayCommand]
    private async Task OptimizeAllAsync()
    {
        foreach (var v in Volumes.Where(v => v.Recommended).ToList())
        {
            await v.OptimizeCommand.ExecuteAsync(null);
        }
    }
}

/// <summary>Restore point space of a volume, with the button to set a cap.</summary>
public sealed partial class RestorePointRow(RestorePointStorage info, SystemSpace system, bool isAdmin) : ObservableObject
{
    public RestorePointStorage Info { get; } = info;

    public string Title => L.F("Restore points on {0}:", Info.Letter);

    /// <summary>Why the buttons are off without administrator rights: shown as a tip and read by screen readers.</summary>
    public string? AdminReason => isAdmin ? null : L.T("Needs administrator rights.");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail), nameof(CanLimitNow))]
    [NotifyCanExecuteChangedFor(nameof(LimitCommand))]
    private long? max = info.Max;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LimitCommand))]
    private bool busy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string status = "";

    public bool HasStatus => Status.Length > 0;

    public string Detail => (Max is { } m
            ? L.F("Using {0} · limit {1}", Bytes.Format(Info.Used), Bytes.Format(m))
            : L.F("Using {0} · no limit set", Bytes.Format(Info.Used)))
        + (CanLimitNow
            ? ". " + L.F("A cap of {0}% ({1}) is enough; the oldest points beyond it are deleted.", SystemSpace.SuggestedPercent, Bytes.Format(Info.SuggestedMax))
            : ".");

    public bool CanLimitNow => (Info with { Max = Max }).CanLimit;

    public string LimitButton => L.F("Limit to {0}%", SystemSpace.SuggestedPercent);

    private bool CanLimit => isAdmin && CanLimitNow && !Busy;

    [RelayCommand(CanExecute = nameof(CanLimit))]
    private async Task LimitAsync()
    {
        Busy = true;
        try
        {
            var r = await Task.Run(() => system.LimitRestorePointsAsync(Info, SystemSpace.SuggestedPercent, CancellationToken.None));
            if (r.Ok)
            {
                Max = Info.SuggestedMax;
                Status = L.T("Cap applied.");
            }
            else
            {
                Status = L.F("Could not limit: {0}", OptimizeViewModel.LastLine(r.Output));
            }
        }
        finally
        {
            Busy = false;
        }
    }
}

public sealed partial class VolumeOptimizeRow : ObservableObject
{
    private readonly Optimizer optimizer;
    private readonly bool isAdmin;

    public VolumeOptimizeRow(VolumeOptimization v, Optimizer optimizer, bool isAdmin)
    {
        Info = v;
        this.optimizer = optimizer;
        this.isAdmin = isAdmin;
        recommended = v.Recommended;
        lastText = DescribeLast(v.LastOptimized);
    }

    public VolumeOptimization Info { get; }

    /// <summary>Why the buttons are off without administrator rights: shown as a tip and read by screen readers.</summary>
    public string? AdminReason => isAdmin ? null : L.T("Needs administrator rights.");

    public string Name => Info.Volume.Name;

    public string KindText => Info.Kind switch
    {
        DiskKind.Hdd => L.T("HDD"),
        DiskKind.Ssd => "SSD",
        _ => L.T("Disk"),
    } + $" · {Info.Volume.FileSystem}";

    public string ActionName => Info.ActionName;

    public string FragmentationText => Info.Fragmentation is { } f ? L.F("{0}% fragmented", f) : "";

    public bool HasFragmentation => Info.Fragmentation is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool recommended;

    [ObservableProperty]
    private string lastText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OptimizeCommand), nameof(CheckCommand), nameof(SpotFixCommand))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool busy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string? busyText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FsText), nameof(NeedsFix), nameof(FsOk))]
    private FsCheck? fs;

    public string StatusText => Busy ? BusyText ?? L.T("Working...") : Recommended ? L.T("Optimization recommended now") : L.T("Up to date");

    public string FsText => Fs switch
    {
        null => L.T("File system: not checked yet."),
        FsCheck.NoErrors => L.T("File system: no errors."),
        FsCheck.NeedsSpotFix => L.T("File system: found problems that can be fixed quickly."),
        FsCheck.NeedsFullRepair => L.T("File system: needs a full repair (chkdsk /f on the next restart)."),
        _ => L.T("File system: could not check."),
    };

    public bool NeedsFix => Fs is FsCheck.NeedsSpotFix or FsCheck.NeedsFullRepair;

    public bool FsOk => Fs == FsCheck.NoErrors;

    private bool CanRun => isAdmin && !Busy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task OptimizeAsync()
    {
        Busy = true;
        BusyText = Info.Kind == DiskKind.Hdd ? L.T("Defragmenting (this can take a long time)...") : L.T("Running TRIM...");
        try
        {
            var r = await Task.Run(() => optimizer.OptimizeAsync(Info.Volume.Letter, CancellationToken.None));
            if (r.Ok)
            {
                Recommended = false;
                LastText = L.T("Optimized just now.");
            }
            else
            {
                LastText = L.F("Did not work: {0}", r.Output.Trim().Split('\n').LastOrDefault()?.Trim() ?? L.T("unknown error"));
            }
        }
        finally
        {
            Busy = false;
            BusyText = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CheckAsync()
    {
        Busy = true;
        BusyText = L.T("Checking the file system...");
        try
        {
            Fs = await Task.Run(() => optimizer.CheckFileSystemAsync(Info.Volume.Letter, CancellationToken.None));
        }
        finally
        {
            Busy = false;
            BusyText = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SpotFixAsync()
    {
        Busy = true;
        BusyText = L.T("Fixing...");
        try
        {
            Fs = await Task.Run(() => optimizer.SpotFixAsync(Info.Volume.Letter, CancellationToken.None));
        }
        finally
        {
            Busy = false;
            BusyText = null;
        }
    }

    internal static string DescribeLast(DateTime? last)
    {
        if (last is not { } when)
        {
            return L.T("No optimization record.");
        }
        var days = (int)Math.Floor((DateTime.UtcNow - when).TotalDays);
        var ago = days switch
        {
            <= 0 => L.T("today"),
            1 => L.T("yesterday"),
            _ => L.F("{0} days ago", days),
        };
        return L.F("Last optimized: {0} ({1}).", ago, when.ToLocalTime().ToString("M", CultureInfo.CurrentCulture));
    }
}
