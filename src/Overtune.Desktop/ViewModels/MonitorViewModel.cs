using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Localization;
using Overtune.Core.Monitoring;

namespace Overtune.Desktop.ViewModels;

/// <summary>Monitor page: processor, memory and disk right now, the programs using them, and the spikes recorded
/// while the app is open. Reading starts with the app (or on the first visit when it was not started).</summary>
public sealed partial class MonitorViewModel(Func<ISystemProbe> probeFactory, SpikeLog log) : ObservableObject
{
    public const int HistoryLength = 60;
    private const int TopCount = 8;

    private bool started;
    private SystemSample? last;

    public MeterViewModel Cpu { get; } = new(L.T("PROCESSOR"));

    public MeterViewModel Memory { get; } = new(L.T("MEMORY"));

    public MeterViewModel Disk { get; } = new(L.T("BUSIEST DISK"));

    public ObservableCollection<ProcessRow> Processes { get; } = [];

    public ObservableCollection<SpikeRow> Spikes { get; } = [];

    public IReadOnlyList<string> SortOptions { get; } = [L.T("Processor"), L.T("Memory"), L.T("Disk")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    private bool isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? error;

    [ObservableProperty]
    private int sortIndex;

    public bool ShowContent => !IsLoading && !HasError;

    public bool HasError => Error is not null;

    public bool HasSpikes => Spikes.Count > 0;

    public string SpikesNote { get; } = L.F("Processor, memory or disk above {0}% for {1} or more, with the program behind it. Recorded while Overtune is open.", SpikeDetector.StartAt, SpikeText.Duration(SpikeDetector.MinDuration));

    /// <summary>Starts reading the PC once; later calls do nothing.</summary>
    public void EnsureLoaded()
    {
        if (started)
        {
            return;
        }
        started = true;
        IsLoading = true;
        ShowSpikes(log.Recent());
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            using var probe = await Task.Run(probeFactory);
            var monitor = new ResourceMonitor(probe, log);
            await Task.Run(monitor.Step);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync())
            {
                var (sample, ended) = await Task.Run(monitor.Step);
                if (sample is not null)
                {
                    Show(sample);
                }
                foreach (var spike in ended)
                {
                    Spikes.Insert(0, new SpikeRow(spike));
                }
                if (ended.Count > 0)
                {
                    OnPropertyChanged(nameof(HasSpikes));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            Error = L.F("Could not read the PC's activity: {0}", e.Message);
            IsLoading = false;
        }
    }

    /// <summary>Shows a reading (also used by the render test with sample readings).</summary>
    public void Show(SystemSample sample, IReadOnlyList<SystemSample>? history = null)
    {
        started = true;
        IsLoading = false;
        last = sample;
        foreach (var s in history ?? [sample])
        {
            Cpu.Push(s.Cpu);
            Memory.Push(s.Memory);
            Disk.Push(s.Disk);
        }
        Cpu.Detail = Top(sample, Resource.Cpu) is { } cpuTop ? L.F("Most: {0}, {1}%", cpuTop.Name, Math.Round(cpuTop.Cpu)) : "";
        Memory.Detail = L.F("{0} used of {1}", Bytes.Format(sample.MemoryUsed), Bytes.Format(sample.MemoryTotal));
        Disk.Detail = sample.Disk is null
            ? L.T("Windows does not report disk activity on this PC.")
            : Top(sample, Resource.Disk) is { } diskTop ? L.F("Most: {0}, {1}/s", diskTop.Name, Bytes.Format(diskTop.DiskBytesPerSecond)) : "";
        ShowProcesses();
        OnPropertyChanged(nameof(Spoken));
    }

    /// <summary>The three readings in one sentence, for screen readers (the dials draw them, the text sits inside).</summary>
    public string Spoken => L.F("Processor {0}, memory {1}, disk {2}", Cpu.Text, Memory.Text, Disk.Text);

    public void ShowSpikes(IEnumerable<Spike> spikes)
    {
        Spikes.Clear();
        foreach (var spike in spikes)
        {
            Spikes.Add(new SpikeRow(spike));
        }
        OnPropertyChanged(nameof(HasSpikes));
    }

    [RelayCommand]
    private void ClearSpikes()
    {
        log.Clear();
        ShowSpikes([]);
    }

    partial void OnSortIndexChanged(int value) => ShowProcesses();

    private Resource Sort => SortIndex switch
    {
        1 => Resource.Memory,
        2 => Resource.Disk,
        _ => Resource.Cpu,
    };

    private void ShowProcesses()
    {
        if (last is null)
        {
            return;
        }
        Processes.Clear();
        foreach (var p in Ordered(last, Sort).Take(TopCount))
        {
            Processes.Add(new ProcessRow(p));
        }
    }

    private static ProcessUsage? Top(SystemSample sample, Resource by) =>
        Ordered(sample, by).FirstOrDefault(p => by == Resource.Cpu ? p.Cpu >= 0.5 : p.DiskBytesPerSecond > 0);

    private static IEnumerable<ProcessUsage> Ordered(SystemSample sample, Resource by) => by switch
    {
        Resource.Memory => sample.Processes.OrderByDescending(p => p.MemoryBytes),
        Resource.Disk => sample.Processes.OrderByDescending(p => p.DiskBytesPerSecond).ThenByDescending(p => p.Cpu),
        _ => sample.Processes.OrderByDescending(p => p.Cpu).ThenByDescending(p => p.MemoryBytes),
    };
}

/// <summary>One meter: the value now and the last minute as a line.</summary>
public sealed partial class MeterViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(IsHigh))]
    private double? value;

    [ObservableProperty]
    private IReadOnlyList<double> history = [];

    [ObservableProperty]
    private string detail = "";

    public string Text => Value is { } v ? v.ToString("0", CultureInfo.CurrentCulture) + "%" : "--";

    public bool IsHigh => Value >= SpikeDetector.StartAt;

    public void Push(double? next)
    {
        Value = next;
        if (next is { } v)
        {
            History = [.. History.Skip(Math.Max(0, History.Count - MonitorViewModel.HistoryLength + 1)), v];
        }
    }
}

public sealed class ProcessRow(ProcessUsage usage)
{
    public string Name { get; } = usage.Count > 1 ? $"{usage.Name} ({usage.Count})" : usage.Name;

    public string Cpu { get; } = usage.Cpu.ToString("0.0", CultureInfo.CurrentCulture) + "%";

    public string Memory { get; } = Bytes.Format(usage.MemoryBytes);

    public string Disk { get; } = usage.DiskBytesPerSecond > 0 ? Bytes.Format(usage.DiskBytesPerSecond) + "/s" : "0";
}

public sealed class SpikeRow(Spike spike)
{
    public string When { get; } = spike.Start.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);

    public string Title { get; } = SpikeText.Title(spike);

    public string Culprit { get; } = SpikeText.Culprit(spike);
}
