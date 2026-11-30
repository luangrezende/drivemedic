using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveMedic.Core.Diagnostics;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Desktop.ViewModels;

/// <summary>Diagnostics page: errors, crashes and anomalies Windows recorded, each with advice, and a summary.</summary>
public sealed partial class DiagnosticsViewModel(
    ICommandRunner runner,
    bool isAdmin,
    string systemDrive,
    Func<IReadOnlyList<DiagnosticIssue>, CancellationToken, Task<(string Text, string? Model)>> summarize,
    Action<IssueAction> navigate) : ObservableObject
{
    private bool loaded;

    public ObservableCollection<IssueRow> Issues { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool isLoading;

    [ObservableProperty]
    private string status = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? note;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent), nameof(Headline), nameof(PeriodText), nameof(AllGood), nameof(HasProblems), nameof(HasWarningsOnly))]
    private DiagnosticReport? report;

    [ObservableProperty]
    private string summary = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AiText), nameof(HasAiText))]
    private bool summaryBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AiText), nameof(HasAiText))]
    private string? aiModel;

    public bool IsAdmin => isAdmin;

    public bool HasNote => Note is not null;

    public bool ShowContent => !IsLoading && Report is not null;

    public int Problems => Report?.Problems ?? 0;

    public int Warnings => Report?.Warnings ?? 0;

    public int Tips => Report?.Tips ?? 0;

    public bool HasProblems => Problems > 0;

    public bool HasWarningsOnly => Problems == 0 && Warnings > 0;

    public bool AllGood => Report is not null && Problems == 0 && Warnings == 0;

    public string Headline => Problems > 0 ? L.T("Some things need fixing")
        : Warnings > 0 ? L.T("Nothing serious, a few things to look at")
        : L.T("No problems found");

    public string PeriodText => Report is null ? "" : L.F("Based on what Windows recorded in the last {0} days.", Report.Days);

    public string AiText => SummaryBusy ? L.T("The local AI is reading the list...")
        : AiModel is { } m ? L.F("Summary by the local AI ({0}).", m) : "";

    public bool HasAiText => AiText.Length > 0;

    public void EnsureLoaded()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadAsync();
        }
    }

    private bool CanRefresh => !IsLoading;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task Refresh() => LoadAsync();

    private async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }
        IsLoading = true;
        Status = L.T("Reading what Windows recorded...");
        try
        {
            var progress = new Progress<string>(m => Status = m);
            var result = await Task.Run(() => new DiagnosticsService(runner, isAdmin).RunAsync(DiagnosticsService.DefaultDays, systemDrive, progress, CancellationToken.None));
            Show(result);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Note = L.F("Could not run the diagnostics: {0}", e.Message);
        }
        finally
        {
            IsLoading = false;
        }
        if (Report is { Issues.Count: > 0 } r)
        {
            SummaryBusy = true;
            try
            {
                var (text, model) = await Task.Run(() => summarize(r.Issues, CancellationToken.None));
                Summary = text;
                AiModel = model;
            }
            finally
            {
                SummaryBusy = false;
            }
        }
    }

    /// <summary>Shows a report with the rules' summary; the AI summary, when there is one, replaces it later.</summary>
    public void Show(DiagnosticReport value, string? aiSummary = null, string? model = null)
    {
        loaded = true;
        Issues.Clear();
        foreach (var issue in value.Issues)
        {
            Issues.Add(new IssueRow(issue, Run));
        }
        Note = value.Note;
        Report = value;
        Summary = aiSummary ?? Core.Ai.Advisor.LocalIssueSummary(value.Issues);
        AiModel = aiSummary is null ? null : model;
        OnPropertyChanged(nameof(Problems));
        OnPropertyChanged(nameof(Warnings));
        OnPropertyChanged(nameof(Tips));
    }

    [RelayCommand]
    private static void RelaunchAsAdmin() => AdminRelaunch.Run();

    private void Run(IssueAction action)
    {
        switch (action)
        {
            case IssueAction.ReliabilityMonitor:
                runner.StartDetached("perfmon.exe", "/rel");
                break;
            case IssueAction.DeviceManager:
                runner.StartDetached("mmc.exe", "devmgmt.msc");
                break;
            case IssueAction.TaskManager:
                runner.StartDetached("taskmgr.exe", "");
                break;
            case IssueAction.None:
                break;
            default:
                navigate(action);
                break;
        }
    }
}

public sealed partial class IssueRow(DiagnosticIssue issue, Action<IssueAction> run) : ObservableObject
{
    public DiagnosticIssue Issue => issue;

    public string Title => issue.Title;

    public string Detail => issue.Detail;

    public string Advice => issue.Advice;

    public bool IsProblem => issue.Severity == IssueSeverity.Problem;

    public bool IsAttention => issue.Severity == IssueSeverity.Attention;

    public string SeverityText => issue.Severity switch
    {
        IssueSeverity.Problem => L.T("Problem"),
        IssueSeverity.Attention => L.T("Warning"),
        _ => L.T("Tip"),
    };

    public string ActionText => issue.Action switch
    {
        IssueAction.ReliabilityMonitor => L.T("Open Reliability Monitor"),
        IssueAction.DeviceManager => L.T("Open Device Manager"),
        IssueAction.TaskManager => L.T("Open Task Manager"),
        IssueAction.DisksPage => L.T("Go to Disks"),
        IssueAction.OptimizePage => L.T("Go to Optimize"),
        IssueAction.CleanupPage => L.T("Go to Cleanup"),
        _ => "",
    };

    public bool HasAction => issue.Action != IssueAction.None;

    [RelayCommand]
    private void RunAction() => run(issue.Action);
}
