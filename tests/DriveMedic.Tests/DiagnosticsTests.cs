using DriveMedic.Core.Diagnostics;
using DriveMedic.Core.Disks;

namespace DriveMedic.Tests;

public sealed class IssueRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private static EventRecord Event(string provider, int id, params string[] data) => new(provider, id, Now, data);

    private static IReadOnlyList<DiagnosticIssue> Analyze(params EventRecord[] events) =>
        IssueRules.Analyze(new DiagnosticInput(events, [], null, [], null), 30);

    [Fact]
    public void A_blue_screen_report_is_a_problem_that_names_the_stop_code()
    {
        var issues = Analyze(Event(IssueRules.BugCheck, 1001, "0x0000009f (0x0000000000000003, 0xffffd30f)", @"C:\Windows\Minidump\a.dmp"));

        var bsod = Assert.Single(issues, i => i.Key == "bsod");
        Assert.Equal(IssueSeverity.Problem, bsod.Severity);
        Assert.Contains("DRIVER_POWER_STATE_FAILURE (0x9F)", bsod.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dirty_boot_after_a_blue_screen_is_not_counted_again_as_a_power_loss()
    {
        var issues = Analyze(
            Event(IssueRules.BugCheck, 1001, "0x0000001e (0xffffffffc0000056)"),
            Event(IssueRules.KernelPower, 41, "30", "18446744072635809878"),
            Event(IssueRules.EventLog, 6008, "5:44:32 PM", "11/3/2026"));

        Assert.Equal(1, Assert.Single(issues, i => i.Key == "bsod").Count);
        Assert.DoesNotContain(issues, i => i.Key == "shutdown");
    }

    [Fact]
    public void A_dirty_boot_without_a_stop_code_is_an_unexpected_shutdown()
    {
        var issues = Analyze(Event(IssueRules.KernelPower, 41, "0", "0"), Event(IssueRules.EventLog, 6008, "", ""));

        var off = Assert.Single(issues);
        Assert.Equal("shutdown", off.Key);
        Assert.Equal(1, off.Count);
    }

    [Fact]
    public void A_program_is_listed_only_after_repeated_crashes()
    {
        var issues = Analyze(
            Event(IssueRules.AppError, 1000, "game.exe"), Event(IssueRules.AppError, 1000, "game.exe"),
            Event(IssueRules.AppError, 1000, "editor.exe"), Event(IssueRules.AppError, 1000, "EDITOR.EXE"), Event(IssueRules.AppHang, 1002, "editor.exe"));

        var app = Assert.Single(issues);
        Assert.Equal("app:editor.exe", app.Key);
        Assert.Equal(3, app.Count);
    }

    [Fact]
    public void Low_memory_names_the_program_that_used_the_most()
    {
        var data = new string[24];
        Array.Fill(data, "0");
        data[20] = "vmmemWSL";
        data[23] = "16627728384";

        var low = Assert.Single(Analyze(Event(IssueRules.LowMemory, 2004, data)));

        Assert.Equal("low-memory", low.Key);
        Assert.Contains("vmmemWSL", low.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Disk_errors_say_which_disk()
    {
        var issue = Assert.Single(Analyze(Event(IssueRules.Disk, 7, @"\Device\Harddisk1\DR1")));

        Assert.Equal("disk-bad-blocks", issue.Key);
        Assert.Contains("1", issue.Title, StringComparison.Ordinal);
        Assert.Equal(IssueAction.DisksPage, issue.Action);
    }

    [Theory]
    [InlineData(22)]
    [InlineData(45)]
    public void A_device_that_is_disabled_or_unplugged_is_not_a_problem(int code) =>
        Assert.Null(IssueRules.Device(new DeviceProblem("Webcam", "Camera", code)));

    [Fact]
    public void A_device_without_a_driver_points_to_device_manager()
    {
        var issue = IssueRules.Device(new DeviceProblem("PCI Device", "", 28))!;

        Assert.Contains("28", issue.Detail, StringComparison.Ordinal);
        Assert.Equal(IssueAction.DeviceManager, issue.Action);
    }

    [Theory]
    [InlineData(45_000, 40_000, null)]
    [InlineData(45_000, 27_000, IssueSeverity.Attention)]
    [InlineData(45_000, 20_000, IssueSeverity.Problem)]
    public void Battery_wear_turns_into_an_issue_by_how_much_charge_is_left(long designed, long full, IssueSeverity? expected) =>
        Assert.Equal(expected, IssueRules.Battery(new BatteryCapacity(designed, full))?.Severity);

    [Fact]
    public void A_nearly_full_system_drive_points_to_cleanup()
    {
        var input = new DiagnosticInput([], [], null, [], new SystemFacts(TimeSpan.FromHours(5), "C:", 4L << 30, 500L << 30));

        var issue = Assert.Single(IssueRules.Analyze(input, 30));

        Assert.Equal("system-space", issue.Key);
        Assert.Equal(IssueAction.CleanupPage, issue.Action);
    }

    [Fact]
    public void Issues_come_most_serious_first()
    {
        var input = new DiagnosticInput(
            [Event(IssueRules.Whea, 19), Event(IssueRules.BugCheck, 1001, "0x00000133")],
            [], null,
            [new DiskHealthFact("Disk 0", HealthLevel.Good, "Good")],
            new SystemFacts(TimeSpan.FromDays(20), "C:", 200L << 30, 500L << 30));

        var keys = IssueRules.Analyze(input, 30).Select(i => i.Key).ToList();

        Assert.Equal(["bsod", "whea-corrected", "uptime"], keys);
    }
}

public sealed class DiagnosticsServiceTests
{
    [Fact]
    public void Script_output_is_read_past_progress_noise_and_one_item_lists()
    {
        const string output = """
            #< CLIXML
            <Objs Version="1.1.0.1" xmlns="http://schemas.microsoft.com/powershell/2004/04"><Obj S="progress"><TN RefId="0"><T>x</T></TN></Obj></Objs>
            {"E":{"P":"Application Error","I":1000,"T":"2026-11-13T15:04:05.0000000Z","A":["explorer.exe","10.0"]},"D":{"N":"Webcam","K":"Camera","C":28},"B":{"D":"45000","F":"30000"}}
            """;

        var records = DiagnosticsService.Parse(output)!;

        var e = Assert.Single(records.Events);
        Assert.Equal(("Application Error", 1000, "explorer.exe"), (e.Provider, e.Id, e.Arg(0)));
        Assert.Equal(new DateTime(2026, 11, 13, 15, 4, 5, DateTimeKind.Utc), e.TimeUtc);
        Assert.Equal(28, Assert.Single(records.Devices).Code);
        Assert.Equal(new BatteryCapacity(45000, 30000), records.Battery);
    }

    [Fact]
    public void A_pc_without_a_battery_reports_none()
    {
        var records = DiagnosticsService.Parse("""{"E":[],"D":[],"B":{"D":"0","F":"0"}}""")!;

        Assert.Null(records.Battery);
    }

    [Fact]
    public async Task When_the_event_log_cannot_be_read_the_report_says_so()
    {
        using var box = new Sandbox();

        var report = await new DiagnosticsService(new FakeRunner(), isAdmin: false).RunAsync(30, box.Root, null, CancellationToken.None);

        Assert.NotNull(report.Note);
    }
}

public sealed class IssueSummaryTests
{
    [Fact]
    public void The_summary_without_ai_points_to_the_most_serious_issue()
    {
        DiagnosticIssue[] issues =
        [
            new("uptime", IssueSeverity.Info, "Restart now and then", "", ""),
            new("bsod", IssueSeverity.Problem, "Blue screen", "", ""),
        ];

        Assert.Contains("Blue screen", DriveMedic.Core.Ai.Advisor.LocalIssueSummary(issues), StringComparison.Ordinal);
    }
}
