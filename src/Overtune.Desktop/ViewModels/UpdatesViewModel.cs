using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core.Localization;
using Overtune.Core.Updates;

namespace Overtune.Desktop.ViewModels;

/// <summary>Updates page: programs with a newer version in winget, all checked, updated after a confirmation, all at
/// once or one by one. Each row shows what changed in the new version when its manifest says. App Installer (winget
/// itself) always goes last.</summary>
public sealed partial class UpdatesViewModel(UpdateService service, bool isAdmin, ReleaseNotesSource? notes = null) : ObservableObject
{
    /// <summary>How many manifests are read at the same time.</summary>
    private const int NotesAtOnce = 4;

    private bool loaded;

    public ObservableCollection<UpdateRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent), nameof(IsEmpty), nameof(HasRows))]
    [NotifyCanExecuteChangedFor(nameof(AskUpdateCommand), nameof(ReloadCommand))]
    private bool isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(ShowContent), nameof(IsEmpty), nameof(HasRows))]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskUpdateCommand), nameof(ReloadCommand))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? status;

    /// <summary>Sets the notice's color and icon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIsSuccess), nameof(StatusIsAttention), nameof(StatusIsProblem))]
    private NoticeKind statusKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateText), nameof(ConfirmText))]
    [NotifyCanExecuteChangedFor(nameof(AskUpdateCommand))]
    private int checkedCount;

    [ObservableProperty]
    private bool isConfirming;

    public bool IsAdmin => isAdmin;

    public bool HasError => Error is not null;

    public bool HasStatus => Status is not null;

    public bool StatusIsSuccess => StatusKind == NoticeKind.Success;

    public bool StatusIsAttention => StatusKind == NoticeKind.Attention;

    public bool StatusIsProblem => StatusKind == NoticeKind.Problem;

    private void Notify(string text, NoticeKind kind)
    {
        StatusKind = kind;
        Status = text;
    }

    public bool ShowContent => !IsLoading && !HasError;

    public bool HasRows => ShowContent && Rows.Count > 0;

    public bool IsEmpty => ShowContent && Rows.Count == 0;

    public string UpdateText => CheckedCount == 0 ? L.T("Update") : L.F("Update {0}", CheckedCount);

    public string ConfirmText => L.F("Update the checked programs ({0})? A program that is open may close while it updates.", CheckedCount);

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadAsync();
        }
    }

    internal bool CanAct => !IsBusy && !IsLoading;

    partial void OnIsBusyChanged(bool value) => RowsCanAct();

    partial void OnIsLoadingChanged(bool value) => RowsCanAct();

    private void RowsCanAct()
    {
        foreach (var row in Rows)
        {
            row.AskCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanUpdate => CanAct && CheckedCount > 0;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ReloadAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        IsLoading = true;
        Error = null;
        Status = null;
        try
        {
            Show(await Task.Run(() => service.ListAsync(CancellationToken.None)));
            _ = LoadNotesAsync([.. Rows]);
        }
        catch (InvalidOperationException e)
        {
            Error = e.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Reads what changed in each new version, a few at a time; a row without notes shows none.</summary>
    internal async Task LoadNotesAsync(IReadOnlyList<UpdateRow> rows)
    {
        if (notes is null)
        {
            return;
        }
        using var gate = new SemaphoreSlim(NotesAtOnce);
        await Task.WhenAll(rows.Select(async row =>
        {
            await gate.WaitAsync();
            try
            {
                row.Notes = await Task.Run(() => notes.GetAsync(row.Update, CancellationToken.None));
            }
            finally
            {
                gate.Release();
            }
        }));
    }

    /// <summary>Shows the updates (also used by the render test with sample data).</summary>
    public void Show(IReadOnlyList<AppUpdate> updates)
    {
        loaded = true;
        IsConfirming = false;
        Rows.Clear();
        foreach (var u in updates.OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new UpdateRow(u, this));
        }
        Count();
        Changed();
    }

    internal void Count() => CheckedCount = Rows.Count(r => r.IsChecked);

    private void Changed()
    {
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private void AskUpdate() => IsConfirming = true;

    [RelayCommand]
    private void CancelUpdate() => IsConfirming = false;

    [RelayCommand]
    private Task UpdateAsync()
    {
        IsConfirming = false;
        return RunAsync([.. Rows.Where(r => r.IsChecked)
            .OrderBy(r => string.Equals(r.Update.Id, UpdateService.WingetPackage, StringComparison.OrdinalIgnoreCase))]);
    }

    /// <summary>Updates one program, after the row's own confirmation.</summary>
    internal Task UpdateOneAsync(UpdateRow row) => RunAsync([row]);

    /// <summary>Opens a version's full release notes in the browser.</summary>
    internal void OpenNotes(string url) => service.OpenUrl(url);

    private async Task RunAsync(IReadOnlyList<UpdateRow> todo)
    {
        foreach (var row in Rows)
        {
            row.IsConfirming = false;
        }
        IsBusy = true;
        var done = 0;
        try
        {
            foreach (var row in todo)
            {
                Notify(L.F("Updating {0}...", row.Name), NoticeKind.Info);
                row.Error = null;
                row.IsBusy = true;
                var result = await Task.Run(() => service.UpdateAsync(row.Update, CancellationToken.None));
                row.IsBusy = false;
                row.Error = result.Ok ? null : result.Error;
                if (result.Ok)
                {
                    done++;
                    Rows.Remove(row);
                }
            }
            var text = todo.Count == 1
                ? done == 1 ? L.F("{0} updated.", todo[0].Name) : L.F("{0} was not updated. The row says why.", todo[0].Name)
                : done == todo.Count ? L.F("Programs updated: {0}.", done) : L.F("{0} of {1} programs updated. The others say why below.", done, todo.Count);
            Notify(text, Notice.ForBatch(done, todo.Count));
        }
        finally
        {
            IsBusy = false;
            Count();
            Changed();
        }
    }

    [RelayCommand]
    private void CheckAll()
    {
        foreach (var row in Rows)
        {
            row.IsChecked = true;
        }
    }

    [RelayCommand]
    private void ClearChecks()
    {
        foreach (var row in Rows)
        {
            row.IsChecked = false;
        }
    }

    [RelayCommand]
    private void OpenWindowsUpdate() => service.OpenWindowsUpdate();

    [RelayCommand]
    private void DismissStatus() => Status = null;

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();
}

/// <summary>A program with an update: its versions, what changed (when the manifest says) and its own Update button.</summary>
public sealed partial class UpdateRow : ObservableObject
{
    /// <summary>The expanded notes stop here; the link has the rest.</summary>
    private const int MaxNotes = 4000;

    private readonly UpdatesViewModel owner;

    public UpdateRow(AppUpdate update, UpdatesViewModel owner)
    {
        Update = update;
        this.owner = owner;
        isChecked = true;
    }

    public AppUpdate Update { get; }

    public string Name => Update.Name;

    public string Versions => L.F("{0} → {1}", Update.Version, Update.Available);

    /// <summary>What the screen reader says for the row's Update button.</summary>
    public string UpdateName => L.F("Update {0}", Name);

    public string ConfirmText => L.F("Update {0} now? If it is open, it may close while it updates.", Name);

    [ObservableProperty]
    private bool isChecked;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool isConfirming;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? error;

    public bool HasError => Error is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(HasSummary), nameof(ShowSummary), nameof(FullNotes), nameof(CanExpand),
        nameof(HasLink), nameof(HasNotes))]
    private ReleaseNotes? notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSummary), nameof(ExpandText))]
    private bool isExpanded;

    /// <summary>The first sentences of what changed in the new version.</summary>
    public string Summary => Notes?.Summary() ?? "";

    public bool HasSummary => Summary.Length > 0;

    public bool ShowSummary => HasSummary && !IsExpanded;

    public string FullNotes => Notes?.Plain is { Length: > MaxNotes } all ? all[..MaxNotes] + "…" : Notes?.Plain ?? "";

    /// <summary>The summary was cut, so the full notes say more.</summary>
    public bool CanExpand => Summary.EndsWith('…');

    public string ExpandText => IsExpanded ? L.T("Show less") : L.T("Show all notes");

    public bool HasLink => Notes?.Url is not null;

    public bool HasNotes => CanExpand || HasLink;

    partial void OnIsCheckedChanged(bool value) => owner.Count();

    [RelayCommand]
    private void ToggleNotes() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private void OpenNotes()
    {
        if (Notes?.Url is { } url)
        {
            owner.OpenNotes(url);
        }
    }

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private void Ask() => IsConfirming = true;

    private bool CanAsk() => owner.CanAct;

    [RelayCommand]
    private void Cancel() => IsConfirming = false;

    [RelayCommand]
    private Task ConfirmAsync() => owner.UpdateOneAsync(this);
}
