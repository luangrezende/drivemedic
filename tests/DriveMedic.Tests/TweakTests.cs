using DriveMedic.Core.Scanning;
using DriveMedic.Core.Tweaks;

namespace DriveMedic.Tests;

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
        runner.Respond = (_, args) => args == "/getactivescheme"
            ? new CommandResult(0, $"GUID do esquema de energia: {current}  (Meu plano)", false)
            : new CommandResult(0, "", false);
        var plan = TweakCatalog.All().Single(t => t.PowerPlan);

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
        var plan = TweakCatalog.All().Single(t => t.PowerPlan);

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
        var plan = TweakCatalog.All().Single(t => t.PowerPlan);

        Assert.True((await Service().ApplyAsync(plan, CancellationToken.None)).Ok);
        await Service().RevertAsync(plan, CancellationToken.None);

        Assert.Equal($"powercfg.exe /delete {copy}", runner.Commands[^1]);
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
}
