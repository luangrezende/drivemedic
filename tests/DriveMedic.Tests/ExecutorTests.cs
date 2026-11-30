using DriveMedic.Core;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Tests;

public sealed class ExecutorTests
{
    [Fact]
    public async Task Quarantine_moves_the_file_and_undo_puts_it_back()
    {
        using var box = new Sandbox();
        var file = box.File(@"Users\me\Downloads\setup.exe", 4096);
        var finding = new Finding { Path = file, SizeBytes = 4096, IsSelected = true };

        var report = await new Executor(box.Context()).RunAsync([finding], RemovalMode.Quarantine, null, CancellationToken.None);

        Assert.Equal(0, report.Failed);
        Assert.False(File.Exists(file));
        var journal = new Journal(box.App);
        var entry = Assert.Single(journal.ReadAll());
        Assert.Equal(JournalAction.Quarantined, entry.Action);
        Assert.True(entry.CanUndo);
        Assert.Equal(4096, journal.QuarantineBytes());

        var (restored, warnings) = journal.Undo([entry.Id]);

        Assert.Equal(1, restored);
        Assert.Empty(warnings);
        Assert.True(File.Exists(file));
        Assert.False(Assert.Single(journal.ReadAll()).CanUndo);
    }

    [Fact]
    public async Task Regenerable_cache_is_deleted_even_in_quarantine_mode()
    {
        using var box = new Sandbox();
        var cache = box.Dir(@"Users\me\AppData\Local\npm-cache");
        box.File(@"Users\me\AppData\Local\npm-cache\_cacache\blob", 8192);
        var finding = new Finding
        {
            Path = cache,
            IsDirectory = true,
            SizeBytes = 8192,
            Action = ActionKind.CleanContents,
            Targets = [cache],
            Regenerable = true,
        };

        var report = await new Executor(box.Context()).RunAsync([finding], RemovalMode.Quarantine, null, CancellationToken.None);

        Assert.Equal(8192, report.FreedBytes);
        Assert.True(Directory.Exists(cache));
        Assert.Empty(Directory.EnumerateFileSystemEntries(cache));
        Assert.Equal(0, new Journal(box.App).QuarantineBytes());
    }

    [Fact]
    public async Task User_temp_is_emptied_even_though_the_folder_itself_is_protected()
    {
        using var box = new Sandbox();
        var old = box.File(@"Users\me\AppData\Local\Temp\setup-leftover\data.tmp", 4096, DateTime.Now.AddDays(-5));
        var finding = new Finding
        {
            Path = box.Env.Temp,
            IsDirectory = true,
            Action = ActionKind.CleanContents,
            Targets = [box.Env.Temp],
            Regenerable = true,
            KeepNewerThan = TimeSpan.FromHours(24),
        };

        var report = await new Executor(box.Context()).RunAsync([finding], RemovalMode.Delete, null, CancellationToken.None);

        Assert.Equal(0, report.Failed);
        Assert.False(File.Exists(old));
        Assert.True(Directory.Exists(box.Env.Temp));
    }

    [Fact]
    public void Only_temp_can_be_emptied_among_protected_roots()
    {
        using var box = new Sandbox();
        var safety = new Safety(box.Env, box.App);

        Assert.Null(safety.ReasonUnsafeToEmpty(box.Env.Temp));
        Assert.NotNull(safety.ReasonUnsafeToEmpty(box.Env.UserProfile));
        Assert.NotNull(safety.ReasonUnsafeToEmpty(box.Env.Downloads));
        Assert.NotNull(safety.ReasonUnsafe(box.Env.Temp));
    }

    [Fact]
    public async Task A_path_that_became_unsafe_is_refused()
    {
        using var box = new Sandbox();
        var system = box.File(@"Windows\System32\driver.sys");
        var finding = new Finding { Path = system, SizeBytes = 1024 };

        var report = await new Executor(box.Context()).RunAsync([finding], RemovalMode.Delete, null, CancellationToken.None);

        Assert.Equal(1, report.Failed);
        Assert.True(File.Exists(system));
    }

    [Fact]
    public void Recycle_bin_runs_before_files_and_vhdx_compaction_after_docker_prune()
    {
        var file = new Finding { Path = @"C:\x\a.bin" };
        var vhdx = new Finding { Path = "vhdx", Action = ActionKind.Special, SpecialId = "vhdx" };
        var docker = new Finding { Path = "docker", Action = ActionKind.Special, SpecialId = "docker-prune" };
        var bin = new Finding { Path = "recycle-bin", Action = ActionKind.Special, SpecialId = SystemActionsScanner.RecycleBin };

        var order = Executor.Order([vhdx, file, docker, bin]).ToList();

        Assert.Equal([bin, file, docker, vhdx], order);
    }
}
