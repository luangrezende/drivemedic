using System.Globalization;
using DriveMedic.Core;
using DriveMedic.Core.Ai;
using DriveMedic.Core.Diagnostics;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

internal static class DiagnoseCommand
{
    public static async Task<int> RunAsync(Options options, Settings settings, CancellationToken ct)
    {
        var days = int.TryParse(options.Get("days"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is > 0 and <= 365
            ? d : DiagnosticsService.DefaultDays;
        var runner = new CommandRunner();
        var env = KnownFolders.Real;
        var report = await new DiagnosticsService(runner, Elevation.IsAdmin())
            .RunAsync(days, env.SystemDrive, new SyncProgress<string>(m => Console.Error.WriteLine("  " + m)), ct);
        if (report.Note is { } note)
        {
            Console.Error.WriteLine("  " + note);
        }

        Console.WriteLine();
        Console.WriteLine(L.F("Last {0} days · problems: {1} · warnings: {2} · tips: {3}", days, report.Problems, report.Warnings, report.Tips));
        var (summary, model) = options.Has("no-ai")
            ? (Advisor.LocalIssueSummary(report.Issues), null)
            : await Advisor.SummarizeIssuesAsync(report.Issues, settings, runner, env, ct);
        Console.WriteLine(summary);
        if (model is not null)
        {
            Console.WriteLine(L.F("(local AI: {0})", model));
        }
        foreach (var issue in report.Issues)
        {
            Console.WriteLine();
            Console.WriteLine($"[{Level(issue.Severity)}] {issue.Title}");
            Console.WriteLine("  " + issue.Detail);
            Console.WriteLine("  " + L.F("What to do: {0}", issue.Advice));
        }
        return report.Problems > 0 ? 2 : 0;
    }

    internal static string Level(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Problem => L.T("PROBLEM"),
        IssueSeverity.Attention => L.T("WARNING"),
        _ => L.T("TIP"),
    };
}
