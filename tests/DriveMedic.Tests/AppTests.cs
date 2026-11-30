using DriveMedic.Core.Apps;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Tests;

public sealed class AppCatalogTests
{
    [Theory]
    [InlineData("Microsoft.WindowsStore")]
    [InlineData("Microsoft.DesktopAppInstaller")]
    [InlineData("Microsoft.SecHealthUI")]
    [InlineData("Microsoft.Windows.Photos")]
    [InlineData("Microsoft.WindowsCalculator")]
    [InlineData("Microsoft.WindowsNotepad")]
    [InlineData("Microsoft.Paint")]
    [InlineData("Microsoft.WindowsTerminal")]
    [InlineData("Microsoft.ScreenSketch")]
    [InlineData("Microsoft.XboxIdentityProvider")]
    [InlineData("Microsoft.VCLibs.140.00")]
    [InlineData("Microsoft.UI.Xaml.2.8")]
    public void Apps_windows_needs_are_never_offered(string package) =>
        Assert.Null(AppCatalog.Find(AppCatalog.All(), package));

    [Fact]
    public void Wildcards_find_promotional_apps_by_any_publisher() =>
        Assert.Equal("games-promo", AppCatalog.Find(AppCatalog.All(), "king.com.CandyCrushSodaSaga")?.Id);

    [Fact]
    public void Every_app_has_its_own_id() =>
        Assert.Equal(AppCatalog.All().Count, AppCatalog.All().Select(a => a.Id).Distinct().Count());
}

public sealed class AppServiceTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("dm-apps-").FullName;
    private readonly FakeRunner runner = new();

    private AppService Service(bool isAdmin = false) => new(runner, Path.Combine(dir, "removed-apps.json"), isAdmin);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static readonly InstalledApp Weather = new(AppCatalog.All().Single(a => a.Id == "weather"),
        [new AppPackage("Microsoft.BingWeather", "Microsoft.BingWeather_8wekyb3d8bbwe")]);

    private void Answer(string output) => runner.Respond = (_, _) => new CommandResult(0, output, false);

    [Fact]
    public async Task Only_catalog_apps_are_listed_with_all_their_packages()
    {
        Answer("""
            [{"n":"Microsoft.WindowsStore","f":"Microsoft.WindowsStore_8wekyb3d8bbwe"},
            {"n":"Microsoft.Print3D","f":"Microsoft.Print3D_8wekyb3d8bbwe"},
            {"n":"Microsoft.BingWeather","f":"Microsoft.BingWeather_8wekyb3d8bbwe"},
            {"n":"Microsoft.Microsoft3DViewer","f":"Microsoft.Microsoft3DViewer_8wekyb3d8bbwe"}]
            """.ReplaceLineEndings(""));

        var apps = await Service().ListAsync(AppCatalog.All(), CancellationToken.None);

        Assert.Equal(["weather", "3d-apps"], apps.Select(a => a.App.Id));
        Assert.Equal(2, apps[1].Packages.Count);
    }

    [Fact]
    public async Task A_single_package_is_read_too()
    {
        Answer("""{"n":"Microsoft.BingWeather","f":"Microsoft.BingWeather_8wekyb3d8bbwe"}""");

        var apps = await Service().ListAsync(AppCatalog.All(), CancellationToken.None);

        Assert.Equal("weather", Assert.Single(apps).App.Id);
    }

    [Fact]
    public async Task A_removed_app_is_recorded_with_its_store_link()
    {
        Answer("DM:OK");

        var result = await Service().RemoveAsync(Weather, CancellationToken.None);

        Assert.True(result.Ok);
        var removed = Assert.Single(Service().Removed());
        Assert.Equal("ms-windows-store://pdp/?PFN=Microsoft.BingWeather_8wekyb3d8bbwe", removed.StoreLink);
    }

    [Fact]
    public async Task A_failed_removal_says_why_and_is_not_recorded()
    {
        Answer("DM:FAIL Deployment failed with HRESULT: 0x80073CFA");

        var result = await Service().RemoveAsync(Weather, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("Deployment failed with HRESULT: 0x80073CFA", result.Error);
        Assert.Empty(Service().Removed());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Only_an_administrator_removes_the_app_from_the_windows_image(bool isAdmin, bool fromImage)
    {
        Answer("DM:OK");

        await Service(isAdmin).RemoveAsync(Weather, CancellationToken.None);

        Assert.Equal(fromImage, FakeRunner.Script(runner.Commands.Single()).Contains("Remove-AppxProvisionedPackage", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_package_name_that_could_break_the_script_never_runs()
    {
        var odd = Weather with { Packages = [new AppPackage("x'; Remove-Item C:\\ -Recurse; '", "f")] };

        var result = await Service().RemoveAsync(odd, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task An_app_installed_again_is_forgotten()
    {
        Answer("DM:OK");
        await Service().RemoveAsync(Weather, CancellationToken.None);

        Service().Forget(["weather"]);

        Assert.Empty(Service().Removed());
    }
}
