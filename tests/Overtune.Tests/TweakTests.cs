using Overtune.Core.Scanning;
using Overtune.Core.Tweaks;

namespace Overtune.Tests;

public sealed class TweakServiceTests : IDisposable
{
    private const string Key = @"Software\Test";
    private readonly string dir = Directory.CreateTempSubdirectory("dm-tweaks-").FullName;
    private readonly FakeRegistry registry = new();
    private readonly FakeRunner runner = new();

    private static readonly Tweak TwoValues = new("two", TweakCategory.Windows, "Two", "", TweakEffect.Now,
    [
        new RegSetting(RegHive.CurrentUser, Key, "A", RegValue.Dword(0), RegValue.Dword(1)),
        new RegSetting(RegHive.CurrentUser, Key, "B", RegValue.Dword(0), null),
    ]);

    private static readonly Tweak MachineWide = new("machine", TweakCategory.Privacy, "Machine", "", TweakEffect.Now,
        [new RegSetting(RegHive.LocalMachine, Key, "C", RegValue.Dword(1), null)]);

    private TweakService Service(bool isAdmin = false) => new(registry, runner, Path.Combine(dir, "tweaks.json"), isAdmin);

    /// <summary>powercfg that remembers the active plan.</summary>
    private void ActivePlan(string start)
    {
        var active = start;
        runner.Respond = (_, args) =>
        {
            if (args.StartsWith("/setactive ", StringComparison.Ordinal))
            {
                active = args[11..];
            }
            return new CommandResult(0, args == "/getactivescheme" ? $"GUID do esquema de energia: {active}  (Meu plano)" : "", false);
        };
    }

    private static Tweak ServiceTweak(params string[] services) => new("svc", TweakCategory.Services, "Svc", "", TweakEffect.Restart,
        [.. services.Select(s => new RegSetting(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + s, "Start", RegValue.Dword(4), RegValue.Dword(3)) { MustExist = true })]);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Fact]
    public async Task Undo_puts_back_the_values_that_were_there_before()
    {
        registry.Values[(RegHive.CurrentUser, Key, "A")] = RegValue.Dword(5);

        await Service().ApplyAsync(TwoValues, CancellationToken.None);
        await Service().RevertAsync(TwoValues, CancellationToken.None);

        Assert.Equal(RegValue.Dword(5), registry.Get(RegHive.CurrentUser, Key, "A"));
        Assert.Null(registry.Get(RegHive.CurrentUser, Key, "B"));
    }

    [Fact]
    public async Task A_tweak_is_on_only_when_every_value_matches()
    {
        await Service().ApplyAsync(TwoValues, CancellationToken.None);
        registry.Values[(RegHive.CurrentUser, Key, "B")] = RegValue.Dword(1);

        var status = Assert.Single(await Service().ReadAsync([TwoValues], CancellationToken.None));

        Assert.False(status.IsOn);
        Assert.True(status.ChangedByApp);
    }

    [Fact]
    public async Task A_missing_value_counts_as_the_windows_default()
    {
        var onByDefault = new Tweak("default-on", TweakCategory.Games, "On", "", TweakEffect.Now,
            [new RegSetting(RegHive.CurrentUser, Key, "D", RegValue.Dword(1), RegValue.Dword(1))]);

        var status = Assert.Single(await Service().ReadAsync([onByDefault], CancellationToken.None));

        Assert.True(status.IsOn);
    }

    [Fact]
    public async Task Undoing_a_tweak_the_app_did_not_apply_restores_the_windows_defaults()
    {
        registry.Values[(RegHive.CurrentUser, Key, "A")] = RegValue.Dword(0);
        registry.Values[(RegHive.CurrentUser, Key, "B")] = RegValue.Dword(0);

        await Service().RevertAsync(TwoValues, CancellationToken.None);

        Assert.Equal(RegValue.Dword(1), registry.Get(RegHive.CurrentUser, Key, "A"));
        Assert.Null(registry.Get(RegHive.CurrentUser, Key, "B"));
    }

    [Fact]
    public async Task Applying_again_keeps_the_values_from_before_the_first_time()
    {
        registry.Values[(RegHive.CurrentUser, Key, "A")] = RegValue.Dword(5);
        await Service().ApplyAsync(TwoValues, CancellationToken.None);
        registry.Values[(RegHive.CurrentUser, Key, "A")] = RegValue.Dword(9);

        await Service().ApplyAsync(TwoValues, CancellationToken.None);
        await Service().RevertAsync(TwoValues, CancellationToken.None);

        Assert.Equal(RegValue.Dword(5), registry.Get(RegHive.CurrentUser, Key, "A"));
    }

    [Fact]
    public async Task A_write_that_fails_halfway_leaves_the_registry_as_it_was()
    {
        registry.Values[(RegHive.CurrentUser, Key, "A")] = RegValue.Dword(5);
        registry.FailOnSet = 2;

        var result = await Service().ApplyAsync(TwoValues, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(RegValue.Dword(5), registry.Get(RegHive.CurrentUser, Key, "A"));
        Assert.Empty(Service().ChangedByApp());
    }

    [Fact]
    public async Task A_machine_wide_tweak_needs_administrator_rights()
    {
        var result = await Service(isAdmin: false).ApplyAsync(MachineWide, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(registry.Values);
    }

    [Fact]
    public async Task The_power_plan_goes_back_to_the_one_in_use_before()
    {
        const string current = "11111111-2222-3333-4444-555555555555";
        ActivePlan(current);
        var plan = TweakCatalog.All().Single(t => t.Id == "power-plan");

        await Service().ApplyAsync(plan, CancellationToken.None);
        await Service().RevertAsync(plan, CancellationToken.None);

        Assert.Equal($"powercfg.exe /setactive {TweakService.HighPerformanceScheme}", runner.Commands[1]);
        Assert.Equal($"powercfg.exe /setactive {current}", runner.Commands[^1]);
    }

    [Fact]
    public async Task A_power_plan_windows_refuses_is_not_listed_as_changed()
    {
        runner.Respond = (_, args) => args == "/getactivescheme"
            ? new CommandResult(0, $"Power Scheme GUID: {TweakService.BalancedScheme}  (Balanced)", false)
            : new CommandResult(1, "", false);
        var plan = TweakCatalog.All().Single(t => t.Id == "power-plan");

        var result = await Service().ApplyAsync(plan, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(Service().ChangedByApp());
    }

    [Fact]
    public async Task A_hidden_high_performance_plan_is_copied_and_the_copy_removed_on_undo()
    {
        const string copy = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
        runner.Respond = (_, args) => args switch
        {
            "/getactivescheme" => new CommandResult(0, $"Power Scheme GUID: {TweakService.BalancedScheme}  (Balanced)", false),
            _ when args.StartsWith("/duplicatescheme", StringComparison.Ordinal) => new CommandResult(0, $"Power Scheme GUID: {copy}  (High performance)", false),
            _ when args == $"/setactive {TweakService.HighPerformanceScheme}" => new CommandResult(1, "", false),
            _ => new CommandResult(0, "", false),
        };
        var plan = TweakCatalog.All().Single(t => t.Id == "power-plan");

        Assert.True((await Service().ApplyAsync(plan, CancellationToken.None)).Ok);
        await Service().RevertAsync(plan, CancellationToken.None);

        Assert.Equal($"powercfg.exe /delete {copy}", runner.Commands[^1]);
    }

    [Fact]
    public async Task Undoing_a_power_plan_that_is_no_longer_in_use_keeps_the_current_plan()
    {
        const string before = "11111111-2222-3333-4444-555555555555";
        ActivePlan(before);
        var high = TweakCatalog.All().Single(t => t.Id == "power-plan");
        var ultimate = TweakCatalog.All().Single(t => t.Id == "ultimate-power");

        await Service().ApplyAsync(high, CancellationToken.None);
        await Service().ApplyAsync(ultimate, CancellationToken.None);
        await Service().RevertAsync(high, CancellationToken.None);

        Assert.Equal($"powercfg.exe /setactive {TweakService.UltimatePerformanceScheme}", runner.Commands.Last(c => c.Contains("/setactive", StringComparison.Ordinal)));
        Assert.DoesNotContain("power-plan", Service().ChangedByApp());
    }

    [Fact]
    public async Task A_service_that_does_not_exist_is_never_created()
    {
        registry.Keys.Add((RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Here"));
        var tweak = ServiceTweak("Here", "Gone");

        var result = await Service(isAdmin: true).ApplyAsync(tweak, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(RegValue.Dword(4), registry.Get(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Here", "Start"));
        Assert.False(registry.KeyExists(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Gone"));
    }

    [Fact]
    public async Task A_tweak_with_nothing_on_this_pc_is_not_available()
    {
        var tweak = ServiceTweak("Gone");

        var status = Assert.Single(await Service(isAdmin: true).ReadAsync([tweak], CancellationToken.None));
        var result = await Service(isAdmin: true).ApplyAsync(tweak, CancellationToken.None);

        Assert.False(status.Available);
        Assert.False(status.CanChange);
        Assert.False(result.Ok);
        Assert.Empty(registry.Values);
        Assert.Empty(Service().ChangedByApp());
    }
}

public sealed class TweakCatalogTests
{
    [Fact]
    public void Every_tweak_has_its_own_id() =>
        Assert.Equal(TweakCatalog.All().Count, TweakCatalog.All().Select(t => t.Id).Distinct().Count());

    [Fact]
    public void Presets_never_include_tweaks_with_a_trade_off() =>
        Assert.All(TweakCatalog.PresetIds.SelectMany(p => TweakCatalog.Preset(TweakCatalog.All(), p, hasBattery: false)), t => Assert.False(t.Careful));

    [Fact]
    public void On_a_laptop_the_gaming_preset_keeps_the_balanced_power_plan()
    {
        Assert.Contains(TweakCatalog.Preset(TweakCatalog.All(), TweakCatalog.Gaming, hasBattery: false), t => t.PowerPlan);
        Assert.DoesNotContain(TweakCatalog.Preset(TweakCatalog.All(), TweakCatalog.Gaming, hasBattery: true), t => t.PowerPlan);
    }

    // The GUIDs Windows ships for its plans (powercfg /list on a stock install; Microsoft Learn, "Power scheme GUIDs").
    // A wrong one makes powercfg refuse the plan, so the tweak always fails.
    [Theory]
    [InlineData(TweakService.HighPerformanceScheme, "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")]
    [InlineData(TweakService.BalancedScheme, "381b4222-f694-41f0-9685-ff5bb260df2e")]
    [InlineData(TweakService.UltimatePerformanceScheme, "e9a42b02-d5df-448d-aa00-03f14749eb61")]
    public void Power_plans_use_the_guids_windows_ships(string used, string windows) => Assert.Equal(windows, used);

    [Fact]
    public void Services_are_only_changed_when_they_exist() =>
        Assert.All(TweakCatalog.All().Where(t => t.Category == TweakCategory.Services).SelectMany(t => t.Settings), s => Assert.True(s.MustExist));
}
