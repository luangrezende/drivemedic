using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core.Localization;
using Overtune.Core.Tweaks;

namespace Overtune.Desktop.ViewModels;

/// <summary>Tweaks page: Windows settings for games, speed and privacy, each a switch that applies or undoes it
/// right away, plus presets. A restore point is made before the first change of the session.</summary>
public sealed partial class TweaksViewModel(TweakService service, bool isAdmin, bool hasBattery) : ObservableObject
{
    private readonly IReadOnlyList<Tweak> tweaks = TweakCatalog.All();
    private bool loaded;
    private bool restorePointTried;

    public ObservableCollection<TweakGroup> Groups { get; } = [];

    public IReadOnlyList<PresetItem> Presets => [.. TweakCatalog.PresetIds.Select(p => new PresetItem(p, TweakCatalog.PresetTitle(p), ApplyPresetCommand))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    [NotifyCanExecuteChangedFor(nameof(ApplyPresetCommand), nameof(UndoAllCommand))]
    private bool isLoading;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyPresetCommand), nameof(UndoAllCommand))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus), nameof(HasNotice), nameof(StatusIsSuccess), nameof(StatusIsAttention), nameof(StatusIsProblem))]
    private string? status;

    /// <summary>Sets the notice's color and icon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIsSuccess), nameof(StatusIsAttention), nameof(StatusIsProblem))]
    private NoticeKind statusKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRestartNote), nameof(HasNotice), nameof(StatusIsSuccess), nameof(StatusIsAttention), nameof(StatusIsProblem))]
    private string? restartNote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangedText))]
    [NotifyCanExecuteChangedFor(nameof(UndoAllCommand))]
    private int changedCount;

    public bool IsAdmin => isAdmin;

    public bool ShowContent => !IsLoading;

    public bool HasStatus => Status is not null;

    /// <summary>
    /// The status and the restart note share one notice, so two banners never stack over the presets. The note alone
    /// is a heads-up (yellow); with a status, the status sets the color.
    /// </summary>
    public bool HasNotice => HasStatus || HasRestartNote;

    private NoticeKind NoticeColor => HasStatus ? StatusKind : NoticeKind.Attention;

    public bool StatusIsSuccess => NoticeColor == NoticeKind.Success;

    public bool StatusIsAttention => NoticeColor == NoticeKind.Attention;

    public bool StatusIsProblem => NoticeColor == NoticeKind.Problem;

    private void Notify(string text, NoticeKind kind)
    {
        StatusKind = kind;
        Status = text;
    }

    public bool HasRestartNote => RestartNote is not null;

    public string ChangedText => ChangedCount == 0
        ? L.T("Nothing changed yet. Every switch can be turned back off.")
        : L.F("{0} changed by Overtune. Each one can be undone; the previous values are saved.", ChangedCount);

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var statuses = await Task.Run(() => service.ReadAsync(tweaks, CancellationToken.None));
            Show(statuses);
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Shows tweak states (also used by the render test with sample states).</summary>
    public void Show(IReadOnlyList<TweakStatus> statuses)
    {
        loaded = true;
        Groups.Clear();
        foreach (var g in statuses.GroupBy(s => s.Tweak.Category))
        {
            Groups.Add(new TweakGroup(TweakCatalog.CategoryTitle(g.Key), [.. g.Select(s => new TweakRow(s, ChangeAsync))]));
        }
        ChangedCount = statuses.Count(s => s.ChangedByApp);
    }

    private IEnumerable<TweakRow> Rows => Groups.SelectMany(g => g.Rows);

    private bool CanChange => !IsBusy && !IsLoading;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ApplyPresetAsync(string preset)
    {
        var ids = TweakCatalog.Preset(tweaks, preset, hasBattery).Select(t => t.Id).ToHashSet();
        var todo = Rows.Where(r => ids.Contains(r.Tweak.Id) && !r.IsOn && r.CanChange).ToList();
        if (todo.Count == 0)
        {
            Notify(L.F("Everything in “{0}” is already on.", TweakCatalog.PresetTitle(preset)), NoticeKind.Info);
            return;
        }
        await RunAsync(todo, on: true);
        var on = todo.Count(r => r.IsOn);
        Notify(L.F("“{0}” applied: {1} changed.", TweakCatalog.PresetTitle(preset), on), Notice.ForBatch(on, todo.Count));
    }

    private bool CanUndoAll => CanChange && ChangedCount > 0;

    [RelayCommand(CanExecute = nameof(CanUndoAll))]
    private async Task UndoAllAsync()
    {
        var changed = service.ChangedByApp().ToHashSet();
        var todo = Rows.Where(r => changed.Contains(r.Tweak.Id) && r.CanChange).ToList();
        await RunAsync(todo, on: false);
        var back = todo.Count(r => !r.IsOn);
        Notify(L.T("Everything Overtune changed is back as it was."), Notice.ForBatch(back, todo.Count));
    }

    private Task ChangeAsync(TweakRow row, bool on) => RunAsync([row], on);

    private async Task RunAsync(IReadOnlyList<TweakRow> rows, bool on)
    {
        IsBusy = true;
        try
        {
            if (on && isAdmin && !restorePointTried)
            {
                restorePointTried = true;
                Notify(L.T("Creating a restore point first..."), NoticeKind.Info);
                var why = await Task.Run(() => service.CreateRestorePointAsync(CancellationToken.None));
                Notify(why ?? L.T("Restore point created."), why is null ? NoticeKind.Success : NoticeKind.Attention);
            }
            foreach (var row in rows)
            {
                row.IsBusy = true;
                var result = await Task.Run(() => on ? service.ApplyAsync(row.Tweak, CancellationToken.None) : service.RevertAsync(row.Tweak, CancellationToken.None));
                row.IsBusy = false;
                row.Error = result.Ok ? null : result.Error;
                row.Show(result.Ok ? on : !on);
                if (result.Ok && on && row.Tweak.PowerPlan)
                {
                    // Only one power plan can be active.
                    foreach (var other in Rows.Where(r => r != row && r.Tweak.PowerPlan))
                    {
                        other.Show(false);
                    }
                }
                if (result.Ok && row.Tweak.Effect != TweakEffect.Now)
                {
                    RestartNote = row.Tweak.Effect == TweakEffect.Restart || RestartNote == L.T("Some changes show after you restart the PC.")
                        ? L.T("Some changes show after you restart the PC.")
                        : L.T("Some changes show after you sign out and back in.");
                }
            }
            ChangedCount = service.ChangedByApp().Count;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Closing the notice clears both lines.</summary>
    [RelayCommand]
    private void DismissStatus()
    {
        Status = null;
        RestartNote = null;
    }

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();
}

public sealed record TweakGroup(string Title, IReadOnlyList<TweakRow> Rows);

public sealed record PresetItem(string Id, string Title, IAsyncRelayCommand<string> Command);

public sealed partial class TweakRow : ObservableObject
{
    private readonly Func<TweakRow, bool, Task> change;
    private bool isOn;
    private bool quiet;

    public TweakRow(TweakStatus status, Func<TweakRow, bool, Task> change)
    {
        this.change = change;
        Tweak = status.Tweak;
        CanChange = status.CanChange;
        Available = status.Available;
        isOn = status.IsOn;
    }

    public Tweak Tweak { get; }

    public bool CanChange { get; }

    public bool Available { get; }

    public string Title => Tweak.Title;

    public string Description => Tweak.Description;

    public bool Careful => Tweak.Careful;

    public string Notes => string.Join(" · ", new[]
    {
        Tweak.Effect switch
        {
            TweakEffect.SignOut => L.T("After signing out"),
            TweakEffect.Restart => L.T("After a restart"),
            _ => null,
        },
        DisabledReason,
    }.OfType<string>());

    /// <summary>Why the switch cannot be flipped, if it cannot: in the notes, as a tip and for screen readers.</summary>
    public string? DisabledReason => !Available ? L.T("Not on this PC") : Tweak.NeedsAdmin && !CanChange ? L.T("Needs administrator") : null;

    public bool HasNotes => Notes.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabled))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? error;

    public bool HasError => Error is not null;

    public bool IsEnabled => CanChange && !IsBusy;

    /// <summary>Bound to the switch: flipping it applies or undoes the tweak.</summary>
    public bool IsOn
    {
        get => isOn;
        set
        {
            if (SetProperty(ref isOn, value) && !quiet)
            {
                _ = change(this, value);
            }
        }
    }

    /// <summary>Sets the switch without applying anything.</summary>
    internal void Show(bool on)
    {
        quiet = true;
        IsOn = on;
        quiet = false;
    }
}
