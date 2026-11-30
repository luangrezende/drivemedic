using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core.Apps;
using Overtune.Core.Localization;

namespace Overtune.Desktop.ViewModels;

/// <summary>Remove apps page: the preinstalled Store apps from <see cref="AppCatalog"/> found on this PC, the usually
/// unwanted ones checked, removed after a confirmation. Removed apps stay listed with a link to get them back.</summary>
public sealed partial class AppsViewModel(AppService service, bool isAdmin) : ObservableObject
{
    private readonly IReadOnlyList<BloatApp> catalog = AppCatalog.All();
    private bool loaded;

    public ObservableCollection<AppRow> Suggested { get; } = [];

    public ObservableCollection<AppRow> Others { get; } = [];

    public ObservableCollection<RemovedRow> Removed { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent), nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(AskRemoveCommand))]
    private bool isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(ShowContent), nameof(IsEmpty))]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskRemoveCommand), nameof(ReloadCommand))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? status;

    /// <summary>Sets the notice's color and icon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIsSuccess), nameof(StatusIsAttention), nameof(StatusIsProblem))]
    private NoticeKind statusKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText), nameof(ConfirmText))]
    [NotifyCanExecuteChangedFor(nameof(AskRemoveCommand))]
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

    public bool IsEmpty => ShowContent && Suggested.Count == 0 && Others.Count == 0;

    public bool HasSuggested => Suggested.Count > 0;

    public bool HasOthers => Others.Count > 0;

    public bool HasRemoved => Removed.Count > 0;

    public string RemoveText => CheckedCount == 0 ? L.T("Remove") : L.F("Remove {0}", CheckedCount);

    public string ConfirmText => L.F("Remove the checked apps ({0}) from this PC? Each one can be installed again from the Microsoft Store.", CheckedCount);

    public string ScopeNote => isAdmin
        ? L.T("Removed for this account and from Windows, so updates and new accounts do not bring them back.")
        : L.T("Removed for this account only. As administrator they also leave Windows, so updates do not bring them back.");

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ReloadAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        IsLoading = true;
        Error = null;
        try
        {
            var apps = await Task.Run(() => service.ListAsync(catalog, CancellationToken.None));
            service.Forget(apps.Select(a => a.App.Id));
            Show(apps, service.Removed());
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

    /// <summary>Shows the installed and removed apps (also used by the render test with sample data).</summary>
    public void Show(IReadOnlyList<InstalledApp> apps, IReadOnlyList<RemovedApp> removed)
    {
        loaded = true;
        IsConfirming = false;
        Suggested.Clear();
        Others.Clear();
        foreach (var app in apps)
        {
            (app.App.Suggested ? Suggested : Others).Add(new AppRow(app, Count));
        }
        Removed.Clear();
        foreach (var r in removed)
        {
            Removed.Add(new RemovedRow(r, OpenStore));
        }
        Count();
        OnPropertyChanged(nameof(HasSuggested));
        OnPropertyChanged(nameof(HasOthers));
        OnPropertyChanged(nameof(HasRemoved));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private IEnumerable<AppRow> Rows => Suggested.Concat(Others);

    private void Count() => CheckedCount = Rows.Count(r => r.IsChecked);

    private bool CanAct => !IsBusy && !IsLoading;

    private bool CanRemove => CanAct && CheckedCount > 0;

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void AskRemove() => IsConfirming = true;

    [RelayCommand]
    private void CancelRemove() => IsConfirming = false;

    [RelayCommand]
    private async Task RemoveAsync()
    {
        IsConfirming = false;
        IsBusy = true;
        var todo = Rows.Where(r => r.IsChecked).ToList();
        var done = 0;
        try
        {
            foreach (var row in todo)
            {
                Notify(L.F("Removing {0}...", row.Name), NoticeKind.Info);
                row.IsBusy = true;
                var result = await Task.Run(() => service.RemoveAsync(row.App, CancellationToken.None));
                row.IsBusy = false;
                row.Error = result.Ok ? null : result.Error;
                if (result.Ok)
                {
                    done++;
                    Suggested.Remove(row);
                    Others.Remove(row);
                }
            }
            Removed.Clear();
            foreach (var r in service.Removed())
            {
                Removed.Add(new RemovedRow(r, OpenStore));
            }
            Notify(done == todo.Count ? L.F("Apps removed: {0}.", done) : L.F("{0} of {1} apps removed. The others say why below.", done, todo.Count),
                Notice.ForBatch(done, todo.Count));
        }
        finally
        {
            IsBusy = false;
            Count();
            OnPropertyChanged(nameof(HasSuggested));
            OnPropertyChanged(nameof(HasOthers));
            OnPropertyChanged(nameof(HasRemoved));
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private void CheckSuggested()
    {
        foreach (var row in Suggested)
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

    private void OpenStore(RemovedApp app) => service.OpenStore(app);

    [RelayCommand]
    private void DismissStatus() => Status = null;

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();
}

public sealed partial class AppRow : ObservableObject
{
    private readonly Action changed;

    public AppRow(InstalledApp app, Action changed)
    {
        App = app;
        this.changed = changed;
        isChecked = app.App.Suggested;
    }

    public InstalledApp App { get; }

    public string Name => App.App.Name;

    public string? Note => App.App.Note;

    public bool HasNote => Note is not null;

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

public sealed class RemovedRow(RemovedApp app, Action<RemovedApp> open)
{
    public string Name { get; } = app.Name;

    public string When { get; } = L.F("Removed on {0}", app.RemovedUtc.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture));

    public IRelayCommand GetBackCommand { get; } = new RelayCommand(() => open(app));
}
