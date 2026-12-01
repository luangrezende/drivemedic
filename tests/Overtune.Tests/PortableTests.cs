using System.Diagnostics;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Disks;
using Overtune.Core.Scanning;
using Overtune.Desktop.ViewModels;

namespace Overtune.Tests;

public sealed class PortableTests
{
    [Fact]
    public void The_marker_file_next_to_the_exe_turns_portable_mode_on()
    {
        using var box = new Sandbox();
        var app = box.Dir("stick-d");
        Assert.Null(PortableLayout.Detect(app));

        box.File(Path.Combine("stick-d", PortableLayout.MarkerName), 0);

        Assert.NotNull(PortableLayout.Detect(app));
        Assert.Null(PortableLayout.Detect(box.Dir("other")));
        Assert.Null(PortableLayout.Detect(null));
    }

    [Fact]
    public void Paths_follow_the_folder_the_stick_is_in_not_a_fixed_drive()
    {
        using var box = new Sandbox();
        var first = box.Dir("D");
        var second = box.Dir("E");
        box.File(Path.Combine("D", PortableLayout.MarkerName), 0);
        box.File(Path.Combine("E", PortableLayout.MarkerName), 0);

        var d = PortableLayout.Detect(first + @"\.")!;
        var e = PortableLayout.Detect(second)!;

        Assert.Equal(Path.Combine(first, "data"), d.DataDir);
        Assert.Equal(Path.Combine(second, "data"), e.DataDir);
        Assert.Equal(Path.Combine(first, "ollama", "ollama.exe"), d.OllamaExe);
        Assert.Equal(Path.Combine(second, "ollama", "models"), e.ModelsDir);
    }

    [Fact]
    public void Portable_data_stays_on_the_stick_and_the_old_profile_folders_are_not_migrated()
    {
        using var box = new Sandbox();
        var stick = box.Dir("stick");
        box.File(Path.Combine("stick", PortableLayout.MarkerName), 0);
        var local = box.Dir("local");
        box.File(Path.Combine("local", "DriveMedic", "settings.json"), 10);

        var paths = AppPaths.Resolve(PortableLayout.Detect(stick), local);

        Assert.Equal(Path.Combine(stick, "data"), paths.Root);
        Assert.True(File.Exists(Path.Combine(local, "DriveMedic", "settings.json")));
        Assert.False(Directory.Exists(Path.Combine(local, "Overtune")));
    }

    [Fact]
    public void Without_the_marker_the_data_folder_is_the_usual_one()
    {
        using var box = new Sandbox();
        var local = box.Dir("local");

        Assert.Equal(Path.Combine(local, "Overtune"), AppPaths.Resolve(null, local).Root);
    }

    [Fact]
    public void Portable_mode_has_no_bundled_ollama_unless_the_exe_is_on_the_stick()
    {
        using var box = new Sandbox();

        Assert.Null(BundledOllama.TryCreate(Stick(box, withOllama: false)));
        Assert.Null(BundledOllama.TryCreate(null));
        Assert.NotNull(BundledOllama.TryCreate(Stick(box, withOllama: true, "with-ollama")));
    }

    [Fact]
    public void Bundled_ollama_starts_serve_with_its_own_models_folder_port_and_profile()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);

        var info = BundledOllama.TryCreate(layout, () => 51234)!.CreateStartInfo();

        Assert.Equal(layout.OllamaExe, info.FileName);
        Assert.Equal("serve", info.Arguments);
        Assert.False(info.UseShellExecute);
        Assert.Equal(layout.ModelsDir, info.Environment[BundledOllama.ModelsVariable]);
        Assert.Equal("127.0.0.1:51234", info.Environment[BundledOllama.HostVariable]);
        Assert.Equal(layout.OllamaHome, info.Environment["USERPROFILE"]);
    }

    [Fact]
    public void Bundled_ollama_takes_a_free_port_that_is_not_the_installed_default()
    {
        using var box = new Sandbox();
        var bundled = BundledOllama.TryCreate(Stick(box, withOllama: true))!;

        Assert.NotEqual(11434, bundled.Port);
        Assert.Equal($"http://127.0.0.1:{bundled.Port}", bundled.Url);
        Assert.Equal(bundled.Url, PortableAi.UrlFor("http://localhost:11434", new PortableAi(bundled)));
        Assert.Equal("http://localhost:11434", PortableAi.UrlFor("http://localhost:11434", null));
    }

    [Fact]
    public async Task Portable_mode_starts_the_bundled_ollama_and_never_installs_or_opens_another()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);
        var server = new OllamaSetupTests.FakeOllama();
        var launched = new List<ProcessStartInfo>();
        var bundled = BundledOllama.TryCreate(layout, () => 51234, info =>
        {
            launched.Add(info);
            server.Running = true;
            return null;
        })!;
        var runner = new FakeRunner();
        runner.Existing.UnionWith(["winget", "ollama", Path.Combine(box.Env.LocalAppData, "Programs", "Ollama", "ollama.exe")]);
        using var http = new HttpClient(server);

        var result = await new OllamaSetup(new OllamaClient(http, bundled.Url), http, runner, box.Env, new PortableAi(bundled))
            .EnsureReadyAsync("", allowDownloads: true, null, CancellationToken.None);

        Assert.True(result.Ready, result.Message);
        Assert.Single(launched);
        Assert.Equal(layout.OllamaExe, launched[0].FileName);
        Assert.Empty(runner.Started);
        Assert.Empty(runner.Ran);
        Assert.Single(server.Pulled);
        Assert.True(Directory.Exists(layout.ModelsDir));
    }

    [Fact]
    public async Task Portable_mode_without_the_bundled_ollama_installs_nothing_starts_nothing_and_downloads_nothing()
    {
        using var box = new Sandbox();
        var runner = new FakeRunner();
        runner.Existing.UnionWith(["winget", "ollama", Path.Combine(box.Env.LocalAppData, "Programs", "Ollama", "ollama.exe")]);
        var server = new OllamaSetupTests.FakeOllama();
        using var http = new HttpClient(server);

        var result = await new OllamaSetup(new OllamaClient(http, "http://ollama"), http, runner, box.Env, new PortableAi(null))
            .EnsureReadyAsync("", allowDownloads: true, null, CancellationToken.None);

        Assert.False(result.Ready);
        Assert.Empty(runner.Ran);
        Assert.Empty(runner.Started);
        Assert.DoesNotContain("ollama.com", server.Hosts);
    }

    [Fact]
    public async Task Portable_mode_with_a_running_server_but_no_model_does_not_download_one()
    {
        using var box = new Sandbox();
        var server = new OllamaSetupTests.FakeOllama { Running = true };
        using var http = new HttpClient(server);

        var result = await new OllamaSetup(new OllamaClient(http, "http://ollama"), http, new FakeRunner(), box.Env, new PortableAi(null))
            .EnsureReadyAsync("", allowDownloads: true, null, CancellationToken.None);

        Assert.False(result.Ready);
        Assert.Empty(server.Pulled);
    }

    [Fact]
    public async Task Portable_mode_never_schedules_the_disk_health_task()
    {
        var runner = new FakeRunner();
        var watch = new HealthWatch(runner, portable: true);

        var scheduled = await watch.ScheduleAsync(@"D:\Overtune.exe", elevated: true, CancellationToken.None);
        var removed = await watch.UnscheduleAsync(CancellationToken.None);

        Assert.False(scheduled.Ok);
        Assert.False(removed.Ok);
        Assert.False(await watch.IsScheduledAsync(CancellationToken.None));
        Assert.Null(await watch.MoveLegacyTaskAsync(@"D:\Overtune.exe", CancellationToken.None));
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task Outside_portable_mode_the_health_task_is_still_scheduled()
    {
        var runner = new FakeRunner();

        await new HealthWatch(runner).ScheduleAsync(@"C:\Overtune.exe", elevated: false, CancellationToken.None);

        Assert.Single(runner.Commands);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Always_administrator_is_ignored_in_portable_mode(bool portable, bool expected) =>
        Assert.Equal(expected, AdminRelaunch.ShouldElevateAtStart(isAdmin: false, alwaysAdmin: true, [], portable));

    [Fact]
    public async Task The_packaging_script_accepts_a_download_whose_sha256_matches_the_release_list()
    {
        using var box = new Sandbox();
        var file = box.File("ollama-windows-amd64.zip", 64);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));

        var result = await CheckHashAsync(file, $"{hash}  ollama-windows-amd64.zip\n{new string('a', 64)}  other.zip");

        Assert.True(result.Ok, result.Output);
    }

    [Fact]
    public async Task The_packaging_script_rejects_a_download_whose_sha256_differs()
    {
        using var box = new Sandbox();
        var file = box.File("ollama-windows-amd64.zip", 64);

        var result = await CheckHashAsync(file, $"{new string('b', 64)}  ollama-windows-amd64.zip");

        Assert.False(result.Ok);
        Assert.Contains("mismatch", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_packaging_script_rejects_a_download_that_is_missing_from_the_release_list()
    {
        using var box = new Sandbox();
        var file = box.File("ollama-windows-amd64.zip", 64);

        var result = await CheckHashAsync(file, $"{new string('c', 64)}  something-else.zip");

        Assert.False(result.Ok);
        Assert.Contains("No SHA256 entry", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_packaging_script_reads_the_dot_slash_names_of_the_official_ollama_release_list()
    {
        using var box = new Sandbox();
        var file = box.File("ollama-windows-amd64.zip", 64);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));

        // Same layout as github.com/ollama/ollama/releases/download/<tag>/sha256sum.txt.
        var result = await CheckHashAsync(file, $"{new string('d', 64)}  ./ollama-windows-amd64-rocm.zip\n{hash}  ./ollama-windows-amd64.zip");

        Assert.True(result.Ok, result.Output);
    }

    [Fact]
    public async Task The_packaging_script_checks_hashes_when_started_from_powershell_7()
    {
        using var box = new Sandbox();
        var file = box.File("ollama-windows-amd64.zip", 64);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        File.WriteAllText(file + ".sha256sum.txt", $"{hash}  ./ollama-windows-amd64.zip");
        // What Windows PowerShell inherits from pwsh: a Utility module it cannot load, ahead of its own.
        var modules = box.Dir("pwsh7-modules");
        var utility = Directory.CreateDirectory(Path.Combine(modules, "Microsoft.PowerShell.Utility")).FullName;
        File.WriteAllText(Path.Combine(utility, "Microsoft.PowerShell.Utility.psd1"),
            "@{ ModuleVersion = '7.0.0.0'; GUID = '1da87e53-152b-403e-98dc-74d7b4d63d59'; PowerShellVersion = '7.0'; " +
            "CompatiblePSEditions = @('Core'); CmdletsToExport = @('Get-FileHash'); NestedModules = 'Microsoft.PowerShell.Commands.Utility.dll' }");

        var result = await RunScriptAsync(
            $"Assert-FileHash -Path '{file}' -ChecksumText (Get-Content -Raw -LiteralPath '{file}.sha256sum.txt') -FileName 'ollama-windows-amd64.zip'",
            before: $"$env:PSModulePath = '{modules};' + $env:PSModulePath");

        Assert.True(result.Ok, result.Output);
    }

    [Fact]
    public async Task The_packaging_script_gives_the_ollama_child_the_same_stick_folders_as_the_app()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);

        var result = await RunScriptAsync($"$v = Get-ProfileVariables '{layout.OllamaDir}'; foreach ($k in $v.Keys) {{ \"$k=$($v[$k])\" }}");

        Assert.True(result.Ok, result.Output);
        var fromScript = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(BundledOllama.ProfileVariables(layout).Select(v => $"{v.Name}={v.Value}"), fromScript);
    }

    [Fact]
    public async Task The_packaging_script_leaves_no_ollama_identity_key_in_the_folder_it_hands_out()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);
        box.File(Path.Combine("stick", "ollama", "home", ".ollama", "id_ed25519"), 387);
        box.File(Path.Combine("stick", "ollama", "models", "blob"), 8);

        var result = await RunScriptAsync($"Clear-StickHome '{layout.OllamaDir}'");

        Assert.True(result.Ok, result.Output);
        Assert.False(Directory.Exists(layout.OllamaHome));
        Assert.True(File.Exists(Path.Combine(layout.ModelsDir, "blob")));
    }

    [Fact]
    public void Bundled_ollama_keeps_temp_and_app_data_folders_on_the_stick()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);

        var info = BundledOllama.TryCreate(layout, () => 51234)!.CreateStartInfo();

        foreach (var name in new[] { "LOCALAPPDATA", "APPDATA", "TEMP", "TMP", "CUDA_CACHE_PATH" })
        {
            Assert.StartsWith(layout.OllamaHome + Path.DirectorySeparatorChar, info.Environment[name], StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Bundled_ollama_children_that_ask_windows_for_app_data_get_the_stick_folders_too()
    {
        // GPU drivers find their cache folders through the shell (known folders), not the variables; Windows derives
        // those from USERPROFILE, so both ways must land in the same place on the stick.
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: true);
        var variables = BundledOllama.ProfileVariables(layout).ToDictionary(v => v.Name, v => v.Value);
        var info = new ProcessStartInfo("powershell.exe",
            "-NoProfile -NonInteractive -Command \"[Environment]::GetFolderPath('LocalApplicationData'); [Environment]::GetFolderPath('ApplicationData')\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        foreach (var (name, value) in variables)
        {
            info.Environment[name] = value;
            Directory.CreateDirectory(value);
        }

        using var child = Process.Start(info)!;
        var output = await child.StandardOutput.ReadToEndAsync();
        await child.WaitForExitAsync();

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal([variables["LOCALAPPDATA"], variables["APPDATA"]], lines, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Portable_mode_reads_disk_health_with_the_smartctl_on_the_stick_and_never_runs_winget()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: false);
        var runner = PcWithOneNvme(smartctl: layout.SmartctlExe);
        runner.Existing.UnionWith(["winget", layout.SmartctlExe, SmartCtl.InstalledPath]);

        var scan = await new DiskService(runner, isAdmin: true, layout).ScanAsync(allowInstall: true, null, CancellationToken.None);

        Assert.DoesNotContain(runner.Commands, c => c.StartsWith("winget", StringComparison.Ordinal));
        Assert.Contains(runner.Commands, c => c.StartsWith(layout.SmartctlExe + " -a -j", StringComparison.Ordinal));
        Assert.Equal(2900, Assert.Single(scan.Disks).Smart!.PowerOnHours);
        Assert.Null(scan.SmartNote);
    }

    [Fact]
    public async Task Portable_mode_without_smartctl_installs_nothing_and_says_where_to_put_it()
    {
        using var box = new Sandbox();
        var layout = Stick(box, withOllama: false);
        var runner = PcWithOneNvme(smartctl: SmartCtl.InstalledPath);
        runner.Existing.Add("winget");

        var scan = await new DiskService(runner, isAdmin: true, layout).ScanAsync(allowInstall: true, null, CancellationToken.None);

        Assert.DoesNotContain(runner.Commands, c => c.StartsWith("winget", StringComparison.Ordinal));
        Assert.Null(Assert.Single(scan.Disks).Smart);
        Assert.Contains("'smartctl' folder", scan.SmartNote, StringComparison.Ordinal);
    }

    private static FakeRunner PcWithOneNvme(string smartctl)
    {
        var runner = new FakeRunner();
        runner.Respond = (exe, args) =>
        {
            if (exe == "powershell.exe" && FakeRunner.Script(args).Contains("Get-PhysicalDisk", StringComparison.Ordinal))
            {
                return new CommandResult(0, DiskFixtures.InventoryRealPc, false);
            }
            if (exe == "winget" && args.Contains(SmartCtl.WingetId, StringComparison.Ordinal))
            {
                runner.Existing.Add(SmartCtl.InstalledPath);
                return new CommandResult(0, "Successfully installed", false);
            }
            return exe == smartctl
                ? new CommandResult(0, args.StartsWith("--scan", StringComparison.Ordinal) ? DiskFixtures.ScanNvme : DiskFixtures.SmartNvme, false)
                : null;
        };
        return runner;
    }

    private static Task<CommandResult> CheckHashAsync(string file, string checksums)
    {
        var list = file + ".sha256sum.txt";
        File.WriteAllText(list, checksums);
        return RunScriptAsync($"Assert-FileHash -Path '{file}' -ChecksumText (Get-Content -Raw -LiteralPath '{list}') -FileName 'ollama-windows-amd64.zip'");
    }

    /// <summary>Runs a command after dot-sourcing the packaging script (only its functions load).</summary>
    private static Task<CommandResult> RunScriptAsync(string command, string before = "")
    {
        var script = Path.Combine(RepoRoot(), "tools", "make-portable.ps1");
        // Progress records reach stderr as CLIXML and would mix with the output.
        var full = $"$ProgressPreference = 'SilentlyContinue'; {before}; . '{script}'; {command}";
        return new CommandRunner().RunAsync("powershell.exe",
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(full)),
            TimeSpan.FromMinutes(1), CancellationToken.None);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Overtune.slnx")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static PortableLayout Stick(Sandbox box, bool withOllama, string name = "stick")
    {
        var dir = box.Dir(name);
        box.File(Path.Combine(name, PortableLayout.MarkerName), 0);
        if (withOllama)
        {
            box.File(Path.Combine(name, "ollama", "ollama.exe"), 1);
        }
        return PortableLayout.Detect(dir)!;
    }
}
