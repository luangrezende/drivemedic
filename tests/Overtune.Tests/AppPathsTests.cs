using Overtune.Core;

namespace Overtune.Tests;

public class AppPathsTests
{
    [Theory]
    [InlineData("DriveMedic")]
    [InlineData("PCCleaner")]
    public void Data_from_an_old_name_moves_to_the_overtune_folder(string oldName)
    {
        using var box = new Sandbox();
        var local = box.Dir("local");
        box.File(Path.Combine("local", oldName, "settings.json"), 10);

        var paths = AppPaths.ForUser(local);

        Assert.Equal(Path.Combine(local, "Overtune"), paths.Root);
        Assert.True(File.Exists(paths.SettingsFile));
        Assert.False(Directory.Exists(Path.Combine(local, oldName)));
    }

    [Fact]
    public void With_both_old_folders_the_newest_name_wins()
    {
        using var box = new Sandbox();
        var local = box.Dir("local");
        box.File(Path.Combine("local", "DriveMedic", "settings.json"), 30);
        box.File(Path.Combine("local", "PCCleaner", "settings.json"), 10);

        var paths = AppPaths.ForUser(local);

        Assert.Equal(30, new FileInfo(paths.SettingsFile).Length);
    }

    [Fact]
    public void An_existing_overtune_folder_is_kept_and_the_old_one_is_left_alone()
    {
        using var box = new Sandbox();
        var local = box.Dir("local");
        box.File(Path.Combine("local", "Overtune", "settings.json"), 20);
        box.File(Path.Combine("local", "DriveMedic", "settings.json"), 10);

        var paths = AppPaths.ForUser(local);

        Assert.Equal(20, new FileInfo(paths.SettingsFile).Length);
        Assert.True(Directory.Exists(Path.Combine(local, "DriveMedic")));
    }
}

public sealed class SettingsDefaultsTests
{
    [Fact]
    public void A_fresh_install_sends_personal_files_to_the_recycle_bin()
    {
        using var box = new Sandbox();
        Assert.Equal(RemovalMode.RecycleBin, Settings.Load(box.App).Mode);
    }
}
