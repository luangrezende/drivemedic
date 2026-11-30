using System.Diagnostics;
using DriveMedic.Core;

namespace DriveMedic.Tests;

public sealed class SafetyTests
{
    [Fact]
    public void Real_windows_folder_is_blocked()
    {
        using var box = new Sandbox();
        var safety = new Safety(box.Env, box.App);
        Assert.False(safety.IsSafe(Path.Combine(KnownFolders.Real.Windows, "System32", "kernel32.dll")));
    }

    [Fact]
    public void Sandbox_windows_temp_is_allowed_but_the_rest_of_windows_is_not()
    {
        using var box = new Sandbox();
        var safety = new Safety(box.Env, box.App);
        Assert.True(safety.IsSafe(Path.Combine(box.Env.Windows, "Temp", "x.tmp")));
        Assert.False(safety.IsSafe(Path.Combine(box.Env.Windows, "System32", "x.tmp")));
    }

    [Fact]
    public void Profile_roots_themselves_are_blocked_but_files_inside_are_not()
    {
        using var box = new Sandbox();
        var safety = new Safety(box.Env, box.App);
        Assert.False(safety.IsSafe(box.Env.UserProfile));
        Assert.False(safety.IsSafe(box.Env.Downloads));
        Assert.True(safety.IsSafe(Path.Combine(box.Env.Downloads, "setup.exe")));
    }

    [Fact]
    public void Anything_inside_a_git_folder_is_blocked()
    {
        using var box = new Sandbox();
        var safety = new Safety(box.Env, box.App);
        Assert.False(safety.IsSafe(Path.Combine(box.Root, "REPO", "app", ".git", "objects", "ab")));
    }
}

public sealed class FileOpsTests
{
    [Fact]
    public void CleanContents_keeps_recent_files_and_deletes_old_ones()
    {
        using var box = new Sandbox();
        var old = box.File(@"Users\me\AppData\Local\Temp\old.tmp", 2048, DateTime.Now.AddDays(-3));
        var fresh = box.File(@"Users\me\AppData\Local\Temp\fresh.tmp", 2048);

        var outcome = FileOps.CleanContents(box.Env.Temp, new Safety(box.Env, box.App), DateTime.Now.AddHours(-24));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.Equal(2048, outcome.FreedBytes);
        Assert.Equal(1, outcome.SkippedRecent);
        Assert.True(Directory.Exists(box.Env.Temp));
    }

    [Fact]
    public void CleanContents_skips_a_locked_file_without_failing()
    {
        using var box = new Sandbox();
        var locked = box.File(@"Users\me\AppData\Local\Temp\locked.tmp");
        var other = box.File(@"Users\me\AppData\Local\Temp\other.tmp");

        DeleteOutcome outcome;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            outcome = FileOps.CleanContents(box.Env.Temp, new Safety(box.Env, box.App), null);
        }

        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(other));
        Assert.Equal(1, outcome.SkippedInUse);
    }

    [Fact]
    public void CleanContents_removes_a_junction_but_never_its_target()
    {
        using var box = new Sandbox();
        var precious = box.File(@"Users\me\Documents\keep\precious.txt");
        var link = Path.Combine(box.Env.Temp, "link");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{Path.GetDirectoryName(precious)}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!)
        {
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }

        FileOps.CleanContents(box.Env.Temp, new Safety(box.Env, box.App), null);

        Assert.False(Directory.Exists(link));
        Assert.True(File.Exists(precious));
    }
}
