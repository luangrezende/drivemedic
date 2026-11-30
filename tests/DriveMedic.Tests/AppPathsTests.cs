using DriveMedic.Core;

namespace DriveMedic.Tests;

public class AppPathsTests
{
    [Fact]
    public void Data_from_the_pc_cleaner_folder_moves_to_the_drivemedic_folder()
    {
        using var box = new Sandbox();
        var local = box.Dir("local");
        box.File(Path.Combine("local", AppPaths.LegacyFolderName, "settings.json"), 10);

        var paths = AppPaths.ForUser(local);

        Assert.Equal(Path.Combine(local, "DriveMedic"), paths.Root);
        Assert.True(File.Exists(paths.SettingsFile));
        Assert.False(Directory.Exists(Path.Combine(local, AppPaths.LegacyFolderName)));
    }

    [Fact]
    public void An_existing_drivemedic_folder_is_kept_and_the_old_one_is_left_alone()
    {
        using var box = new Sandbox();
        var local = box.Dir("local");
        box.File(Path.Combine("local", "DriveMedic", "settings.json"), 20);
        box.File(Path.Combine("local", AppPaths.LegacyFolderName, "settings.json"), 10);

        var paths = AppPaths.ForUser(local);

        Assert.Equal(20, new FileInfo(paths.SettingsFile).Length);
        Assert.True(Directory.Exists(Path.Combine(local, AppPaths.LegacyFolderName)));
    }
}
