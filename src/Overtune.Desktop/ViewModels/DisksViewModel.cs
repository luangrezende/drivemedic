using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Desktop.ViewModels;

/// <summary>Disks page: health of each disk, volume space and firmware updates.</summary>
public sealed partial class DisksViewModel(ICommandRunner runner, bool isAdmin, AppPaths paths, bool portable = false) : ObservableObject
{
    private readonly DiskService service = new(runner, isAdmin, portable ? PortableLayout.Current : null);
    private readonly HealthWatch watch = new(runner, portable);
    private DiskScan? last;
    private bool loaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AlertText), nameof(AlertButton), nameof(AlertOn), nameof(AlertOff))]
    [NotifyCanExecuteChangedFor(nameof(ToggleAlertCommand))]
    private bool? alertEnabled;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleAlertCommand))]
    private bool alertBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlertStatus))]
    private string alertStatus = "";

    public bool HasAlertStatus => AlertStatus.Length > 0;

    public bool AlertOn => AlertEnabled == true;

    public bool AlertOff => AlertEnabled != true;

    public string AlertText => portable ? HealthWatch.PortableNote : AlertEnabled switch
    {
        true => L.T("Alert on: disks are checked daily and you get a notification if one gets worse."),
        false => L.T("Alert off. Turn it on to be notified when a disk gets worse."),
        _ => L.T("Could not tell whether the automatic alert is on."),
    } + (isAdmin || AlertEnabled == true ? "" : " " + L.T("Without administrator, the alert only uses what Windows reports."));

    public string AlertButton => AlertEnabled == true ? L.T("Turn off alert") : L.T("Turn on alert");

    private bool CanToggleAlert => !portable && !AlertBusy && AlertEnabled is not null;

    [RelayCommand(CanExecute = nameof(CanToggleAlert))]
    private async Task ToggleAlertAsync()
    {
        AlertBusy = true;
        try
        {
            if (AlertEnabled == true)
            {
                var r = await Task.Run(() => watch.UnscheduleAsync(CancellationToken.None));
                AlertStatus = r.Ok ? L.T("Alert turned off.") : L.F("Could not turn it off: {0}", OptimizeViewModel.LastLine(r.Output));
                AlertEnabled = r.Ok ? false : AlertEnabled;
                return;
            }
            if (Environment.ProcessPath is not { } exe)
            {
                AlertStatus = L.T("Could not find the Overtune path to schedule it.");
                return;
            }
            var on = await Task.Run(() => watch.ScheduleAsync(exe, isAdmin, CancellationToken.None));
            if (!on.Ok)
            {
                AlertStatus = L.F("Could not turn it on: {0}", OptimizeViewModel.LastLine(on.Output));
                return;
            }
            // Today's state becomes the baseline: the first alert only fires if something gets worse from here on.
            if (last is { Disks.Count: > 0 } scan)
            {
                HealthWatch.Save(HealthWatch.StatePath(paths), scan.Disks.Select(HealthWatch.Snapshot));
            }
            AlertEnabled = true;
            AlertStatus = L.T("Alert turned on. The first check is today at noon (or as soon as the PC starts).");
        }
        finally
        {
            AlertBusy = false;
        }
    }

    public ObservableCollection<DiskCardViewModel> Disks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool isLoading;

    [ObservableProperty]
    private string loadingText = L.T("Reading the disks...");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? note;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private string? error;

    public bool HasNote => Note is not null;

    public bool ShowEmpty => !IsLoading && Error is null && Disks.Count == 0;

    public bool HasDisks => Disks.Count > 0;

    public bool IsAdmin => isAdmin;

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();

    /// <summary>First visit: reads the disks (and installs the health reader if missing).</summary>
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
            var progress = new SyncProgress<string>(m => Dispatcher.UIThread.Post(() => LoadingText = m));
            var alert = Task.Run(async () =>
            {
                if (!portable && Environment.ProcessPath is { } exe)
                {
                    await watch.MoveLegacyTaskAsync(exe, CancellationToken.None);
                }
                return await watch.IsScheduledAsync(CancellationToken.None);
            });
            var scan = await Task.Run(() => service.ScanAsync(allowInstall: true, progress, CancellationToken.None));
            Show(scan, await alert);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Error = L.F("Could not read the disks: {0}", e.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void Show(DiskScan scan, bool? alert = null)
    {
        loaded = true;
        last = scan;
        AlertEnabled = alert;
        Disks.Clear();
        foreach (var s in scan.Disks)
        {
            Disks.Add(new DiskCardViewModel(s, service));
        }
        Note = scan.SmartNote;
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(HasDisks));
    }
}

public sealed record DiskMetric(string Label, string Value);

public sealed record DiskNoteViewModel(string Text, bool IsCritical);

public sealed record VolumeBar(string Name, string Detail, double Percent, bool Low);

public sealed partial class DiskCardViewModel : ObservableObject
{
    private readonly DiskService service;

    public DiskCardViewModel(DiskStatus status, DiskService service)
    {
        this.service = service;
        Status = status;
        var d = status.Disk;
        var s = status.Smart;
        var h = status.Health;
        Title = s?.Model is { Length: > 0 } m ? m : d.Model;
        Subtitle = L.F("{0} · {1} · disk {2}", d.KindText, Bytes.Format(d.Size), d.Number);
        Headline = h.Headline;

        var metrics = new List<DiskMetric>();
        if ((s?.Temperature ?? d.Temperature) is { } t)
        {
            metrics.Add(new(L.T("Temperature"), $"{t} °C"));
        }
        if (h.LifeLeftPercent is { } life)
        {
            metrics.Add(new(L.T("Life left"), $"{life}%"));
        }
        if (h.YearsLeft is { } years)
        {
            metrics.Add(new(L.T("Estimate"), years >= 1 ? L.F("≈ {0:N0} years", years) : L.T("less than 1 year")));
        }
        if (s?.PowerOnHours is { } hours)
        {
            metrics.Add(new(L.T("Power-on hours"), $"{hours:N0} h"));
        }
        if (s?.BytesWritten is { } written)
        {
            metrics.Add(new(L.T("Data written"), Bytes.Format(written)));
        }
        if (s?.UnsafeShutdowns is { } unsafeOff)
        {
            metrics.Add(new(L.T("Unsafe shutdowns"), $"{unsafeOff:N0}"));
        }
        metrics.Add(new("Firmware", s?.Firmware is { Length: > 0 } fw ? fw : d.Firmware.Length > 0 ? d.Firmware : "—"));
        Metrics = metrics;

        Notes = [.. h.Notes.Select(n => new DiskNoteViewModel(n.Text, n.Level == HealthLevel.Critical))];
        Volumes = [.. d.Volumes.Select(v => new VolumeBar(
            $"{v.Name} · {v.FileSystem}",
            L.F("{0} free of {1}", Bytes.Format(v.Free), Bytes.Format(v.Size)),
            v.UsedFraction * 100,
            v.Size > 0 && v.Free < v.Size * 0.1))];

        Tool = status.Tool;
        FirmwareText = Tool is { } tool
            ? L.F("{0} firmware is updated through the official app, {1}.", tool.Vendor, tool.Name) + " "
                + (tool.WingetId is null ? L.T("It is not on winget: the button opens the website.") : L.T("If it is not installed, the app installs it for you."))
            : L.T("No known update app for this manufacturer. Firmware, if any, comes through Windows Update.");
        FirmwareButton = Tool is null ? "" : Tool.WingetId is null ? L.T("Open the website") : L.F("Open {0}", Tool.Name);
    }

    public DiskStatus Status { get; }

    public string Title { get; }

    public string Subtitle { get; }

    public string Headline { get; }

    public bool IsGood => Status.Health.Level == HealthLevel.Good;

    public bool IsAttention => Status.Health.Level == HealthLevel.Attention;

    public bool IsCritical => Status.Health.Level == HealthLevel.Critical;

    public bool IsUnknown => Status.Health.Level == HealthLevel.Unknown;

    public IReadOnlyList<DiskMetric> Metrics { get; }

    public IReadOnlyList<DiskNoteViewModel> Notes { get; }

    public bool HasNotes => Notes.Count > 0;

    public IReadOnlyList<VolumeBar> Volumes { get; }

    public VendorTool? Tool { get; }

    public bool HasTool => Tool is not null;

    public string FirmwareText { get; }

    public string FirmwareButton { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FirmwareCommand))]
    private bool firmwareBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFirmwareStatus))]
    private string firmwareStatus = "";

    public bool HasFirmwareStatus => FirmwareStatus.Length > 0;

    private bool CanFirmware => !FirmwareBusy;

    /// <summary>Installs the manufacturer app if missing and opens it. Without a winget package, opens the website.</summary>
    [RelayCommand(CanExecute = nameof(CanFirmware))]
    private async Task FirmwareAsync()
    {
        if (Tool is not { } tool)
        {
            return;
        }
        FirmwareBusy = true;
        try
        {
            if (tool.WingetId is not null && !await Task.Run(() => service.IsInstalledAsync(tool, CancellationToken.None)))
            {
                FirmwareStatus = L.F("Installing {0}...", tool.Name);
                var problem = await Task.Run(() => service.InstallAsync(tool, CancellationToken.None));
                if (problem is not null)
                {
                    FirmwareStatus = problem + " " + L.T("Opening the manufacturer website.");
                    service.OpenUrl(tool.Url);
                    return;
                }
            }
            service.Open(tool);
            FirmwareStatus = tool.WingetId is null
                ? L.T("Manufacturer website opened.")
                : L.F("{0} opened. Look for \"Firmware\" or \"Update\" in it.", tool.Name);
        }
        finally
        {
            FirmwareBusy = false;
        }
    }

    /// <summary>Volume used for the speed test: the first one on the disk.</summary>
    public char? SpeedLetter => Status.Disk.Volumes.FirstOrDefault()?.Letter;

    public bool CanTestSpeed => SpeedLetter is not null;

    public string SpeedButton => SpeedLetter is { } l ? L.F("Test speed ({0}:)", l) : "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SpeedCommand))]
    private bool speedBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSpeedStatus))]
    private string speedStatus = "";

    public bool HasSpeedStatus => SpeedStatus.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSpeed))]
    private IReadOnlyList<DiskMetric> speedMetrics = [];

    public bool HasSpeed => SpeedMetrics.Count > 0;

    [ObservableProperty]
    private bool speedSlow;

    private bool CanSpeed => !SpeedBusy && SpeedLetter is not null;

    /// <summary>Writes and reads ~1 GB in a temporary file (deleted at the end). Takes 10 to 30 seconds.</summary>
    [RelayCommand(CanExecute = nameof(CanSpeed))]
    private async Task SpeedAsync()
    {
        if (SpeedLetter is not { } letter)
        {
            return;
        }
        SpeedBusy = true;
        SpeedMetrics = [];
        SpeedStatus = L.T("Preparing the test...");
        try
        {
            var system = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
            var folder = SpeedTest.FolderFor(letter, system, Path.GetTempPath());
            var progress = new SyncProgress<string>(m => Dispatcher.UIThread.Post(() => SpeedStatus = m));
            ShowSpeed(await SpeedTest.RunAsync(folder, SpeedOptions.Default, progress, CancellationToken.None));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SpeedStatus = L.F("Could not run the test: {0}", e.Message);
        }
        finally
        {
            SpeedBusy = false;
        }
    }

    public void ShowSpeed(SpeedResult r)
    {
        SpeedMetrics =
        [
            new(L.T("Sequential read"), $"{r.SeqReadMBps:N0} MB/s"),
            new(L.T("Sequential write"), $"{r.SeqWriteMBps:N0} MB/s"),
            new(L.T("Random 4K read"), $"{r.RandomReadMBps:N1} MB/s"),
            new(L.T("Random 4K write"), $"{r.RandomWriteMBps:N1} MB/s"),
        ];
        var verdict = SpeedTest.Judge(Status.Disk, r);
        SpeedSlow = verdict?.Slow == true;
        SpeedStatus = verdict?.Text ?? L.T("Test finished.");
    }
}
