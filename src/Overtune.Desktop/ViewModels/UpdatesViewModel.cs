using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core.Localization;
using Overtune.Core.Updates;

namespace Overtune.Desktop.ViewModels;

/// <summary>Updates page: programs with a newer version in winget, all checked, updated after a confirmation. App
/// Installer (winget itself) always goes last.</summary>
public sealed partial class UpdatesViewModel(UpdateService service, bool isAdmin) : ObservableObject
{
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

    private bool CanAct => !IsBusy && !IsLoading;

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

    /// <summary>Shows the updates (also used by the render test with sample data).</summary>
    public void Show(IReadOnlyList<AppUpdate> updates)
    {
        loaded = true;
        IsConfirming = false;
        Rows.Clear();
        foreach (var u in updates.OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new UpdateRow(u, Count));
        }
        Count();
        Changed();
    }

    private void Count() => CheckedCount = Rows.Count(r => r.IsChecked);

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
    private async Task UpdateAsync()
    {
        IsConfirming = false;
        IsBusy = true;
        var todo = Rows.Where(r => r.IsChecked)
            .OrderBy(r => string.Equals(r.Update.Id, UpdateService.WingetPackage, StringComparison.OrdinalIgnoreCase))
            .ToList();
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
            Notify(done == todo.Count ? L.F("Programs updated: {0}.", done) : L.F("{0} of {1} programs updated. The others say why below.", done, todo.Count),
                Notice.ForBatch(done, todo.Count));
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

public sealed partial class UpdateRow : ObservableObject
{
    private readonly Action changed;

    public UpdateRow(AppUpdate update, Action changed)
    {
        Update = update;
        this.changed = changed;
        isChecked = true;
    }

    public AppUpdate Update { get; }

    public string Name => Update.Name;

    public string Versions => L.F("{0} → {1}", Update.Version, Update.Available);

    [ObservableProperty]
    private bool isChecked;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? error;

    public bool HasError => Error is not null;

    partial void OnIsCheckedChanged(bool value) => changed();
}
