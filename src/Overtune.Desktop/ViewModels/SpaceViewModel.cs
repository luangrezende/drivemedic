using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Disks;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Desktop.ViewModels;

/// <summary>Space page: what takes up the most space, folder by folder, with enter/back and open in Explorer.</summary>
public sealed partial class SpaceViewModel : ObservableObject
{
    private readonly ICommandRunner runner;
    private CancellationTokenSource? cts;
    private bool loaded;

    public SpaceViewModel(ICommandRunner runner, string startPath)
    {
        this.runner = runner;
        currentPath = startPath;
        Drives = [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name)];
    }

    public IReadOnlyList<string> Drives { get; }

    public ObservableCollection<SpaceRowViewModel> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    [NotifyCanExecuteChangedFor(nameof(UpCommand))]
    private string currentPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool isMeasuring;

    [ObservableProperty]
    private string totalText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private string? error;

    public bool CanGoUp => Directory.GetParent(CurrentPath) is not null;

    public bool ShowEmpty => !IsMeasuring && Error is null && Entries.Count == 0;

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = MeasureAsync(CurrentPath);
        }
    }

    [RelayCommand]
    private Task Open(SpaceRowViewModel? row) =>
        row is { IsFolder: true } ? MeasureAsync(row.Path) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private Task Up() => Directory.GetParent(CurrentPath) is { } parent ? MeasureAsync(parent.FullName) : Task.CompletedTask;

    [RelayCommand]
    private Task GoToDrive(string? drive) => drive is null ? Task.CompletedTask : MeasureAsync(drive);

    [RelayCommand]
    private Task Refresh() => MeasureAsync(CurrentPath);

    [RelayCommand]
    private void Reveal(SpaceRowViewModel? row)
    {
        var target = row?.Path ?? CurrentPath;
        runner.StartDetached("explorer.exe", row is { IsFolder: true } || row is null ? $"\"{target}\"" : $"/select,\"{target}\"");
    }

    public async Task MeasureAsync(string path)
    {
        if (cts is not null)
        {
            await cts.CancelAsync();
        }
        cts?.Dispose();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        loaded = true;
        CurrentPath = path;
        Entries.Clear();
        Error = null;
        TotalText = "";
        IsMeasuring = true;
        try
        {
            var progress = new SyncProgress<SpaceEntry>(e => Dispatcher.UIThread.Post(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    Insert(e);
                }
            }));
            var entries = await Task.Run(() => SpaceMap.MeasureAsync(path, TimeSpan.FromSeconds(60), progress, token), token);
            if (!token.IsCancellationRequested)
            {
                Show(path, entries);
            }
        }
        catch (OperationCanceledException)
        {
            // switched folder in the middle of the measurement
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = L.F("Could not open this folder: {0}", e.Message);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsMeasuring = false;
            }
        }
    }

    /// <summary>Final sorted list, with the bar proportional to the folder total.</summary>
    public void Show(string path, IReadOnlyList<SpaceEntry> entries)
    {
        loaded = true;
        CurrentPath = path;
        Entries.Clear();
        var total = entries.Sum(e => e.Bytes);
        foreach (var e in entries.OrderByDescending(e => e.Bytes))
        {
            Entries.Add(new SpaceRowViewModel(e, total));
        }
        TotalText = L.F("{0} in this folder · {1:N0} folders", Bytes.Format(total), entries.Count(e => e.IsFolder));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    private void Insert(SpaceEntry e)
    {
        var i = 0;
        while (i < Entries.Count && Entries[i].Bytes >= e.Bytes)
        {
            i++;
        }
        Entries.Insert(i, new SpaceRowViewModel(e, 0));
    }
}

public sealed class SpaceRowViewModel(SpaceEntry entry, long total)
{
    public string Path => entry.Path;

    public string Name => entry.Name;

    public long Bytes => entry.Bytes;

    public bool IsFolder => entry.IsFolder;

    public string SizeText => (entry.Partial ? "≥ " : "") + Overtune.Core.Bytes.Format(entry.Bytes);

    public string Detail => entry.IsFolder ? L.F("{0:N0} files", entry.Files) : L.F("{0:N0} files directly in this folder", entry.Files);

    /// <summary>0 to 100. While measuring (total = 0) the bar stays empty.</summary>
    public double Percent => total > 0 ? 100.0 * entry.Bytes / total : 0;

    public string PercentText => total > 0 ? $"{Percent:N0}%" : "";

    /// <summary>Holds half or more of the folder: the one bar drawn in red, so the eye goes to it first.</summary>
    public bool IsLarge => Percent >= 50;
}
