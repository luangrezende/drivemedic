using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Core.Ai;

public enum AiSetupStage
{
    Checking,
    Installing,
    Starting,
    DownloadingModel,
    Ready,
    Unavailable,
}

public readonly record struct AiSetupProgress(AiSetupStage Stage, string Message, double? Fraction = null);

public sealed record AiSetupResult(bool Ready, string? Model, string Message);

/// <summary>Gets the local AI ready without the user doing anything: installs Ollama, starts the server and downloads a
/// model suited to the PC. Each step only happens if missing; with everything installed it costs one HTTP call.</summary>
/// <param name="portable">Set in portable mode: only the Ollama bundled on the stick is started, nothing is installed
/// and models go to the stick. Null for a normal install.</param>
public sealed class OllamaSetup(OllamaClient client, HttpClient http, ICommandRunner runner, KnownFolders env, PortableAi? portable = null)
{
    public const string SmallModel = "qwen2.5:3b";
    public const string MediumModel = "qwen2.5:7b";

    private const long GB = 1_000_000_000;
    private const string InstallerUrl = "https://ollama.com/download/OllamaSetup.exe";

    // Installed, Ollama takes about 4 GB (GPU libraries); with slack so Windows does not run out of space.
    private const long InstallNeeds = 6 * GB;

    /// <param name="allowDownloads">False during a scan: only starts what already exists, downloads nothing.</param>
    public async Task<AiSetupResult> EnsureReadyAsync(string configuredModel, bool allowDownloads, IProgress<AiSetupProgress>? progress,
        CancellationToken ct)
    {
        progress?.Report(new(AiSetupStage.Checking, L.T("Looking for the local AI...")));
        if (portable is not null && portable.Bundled is null)
        {
            // Without the bundled Ollama there is nothing to download into; models would land on the customer's PC.
            allowDownloads = false;
        }
        if (!await client.IsRunningAsync(ct).ConfigureAwait(false))
        {
            var problem = portable is not null
                ? await StartBundledAsync(progress, ct).ConfigureAwait(false)
                : await InstallAndStartAsync(allowDownloads, progress, ct).ConfigureAwait(false);
            if (problem is not null)
            {
                return Unavailable(progress, problem);
            }
        }

        var models = await client.ModelsAsync(ct).ConfigureAwait(false);
        var pick = models.Any(m => m.Name == configuredModel) ? configuredModel : OllamaClient.PickModel(models);
        if (pick is null)
        {
            if (!allowDownloads)
            {
                return Unavailable(progress, L.T("The AI does not have a model downloaded yet."));
            }
            var model = ChooseModel(TotalMemory(), FreeBytes());
            if (model is null)
            {
                return Unavailable(progress, L.T("Not enough space to download the AI model. Clean up first; it downloads afterwards."));
            }
            progress?.Report(new(AiSetupStage.DownloadingModel, L.F("Downloading the {0} model (just once)...", model), 0));
            try
            {
                await client.PullAsync(model, new SyncProgress<double>(f =>
                    progress?.Report(new(AiSetupStage.DownloadingModel, L.F("Downloading the {0} model (just once)... {1:P0}", model, f), f))), ct).ConfigureAwait(false);
            }
            catch (OllamaException e)
            {
                return Unavailable(progress, e.Message);
            }
            pick = model;
        }
        client.Model = pick;
        progress?.Report(new(AiSetupStage.Ready, L.F("Local AI ready ({0}).", pick)));
        return new AiSetupResult(true, pick, L.F("Local AI ready ({0}).", pick));
    }

    /// <summary>Finds, installs (if allowed) and starts Ollama on a normal PC. Returns why it failed, or null.</summary>
    private async Task<string?> InstallAndStartAsync(bool allowDownloads, IProgress<AiSetupProgress>? progress, CancellationToken ct)
    {
        var exe = FindOllama();
        if (exe is null)
        {
            if (!allowDownloads)
            {
                return L.T("Ollama is not installed yet.");
            }
            if (FreeBytes() < InstallNeeds)
            {
                return L.F("Not enough space to install the AI (needs {0} free). Clean up first; it installs afterwards.", Bytes.Format(InstallNeeds));
            }
            var problem = await InstallAsync(progress, ct).ConfigureAwait(false);
            exe = FindOllama();
            if (exe is null)
            {
                return problem ?? L.T("The Ollama installation did not finish.");
            }
        }
        progress?.Report(new(AiSetupStage.Starting, L.T("Starting the local AI...")));
        Start(exe);
        return await WaitRunningAsync(TimeSpan.FromSeconds(40), ct).ConfigureAwait(false)
            ? null
            : L.T("Ollama was opened but did not respond. Try restarting the PC.");
    }

    /// <summary>Portable mode: starts the Ollama from the stick as a child of this app. Never installs or opens an
    /// Ollama of the customer's PC. Returns why it failed, or null.</summary>
    private async Task<string?> StartBundledAsync(IProgress<AiSetupProgress>? progress, CancellationToken ct)
    {
        if (portable?.Bundled is not { } bundled)
        {
            return L.T("Portable mode: no local AI is running. Put Ollama in the 'ollama' folder next to Overtune.exe.");
        }
        progress?.Report(new(AiSetupStage.Starting, L.T("Starting the local AI...")));
        try
        {
            bundled.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return L.F("Could not start the bundled AI: {0}", e.Message);
        }
        return await WaitRunningAsync(TimeSpan.FromSeconds(40), ct).ConfigureAwait(false)
            ? null
            : L.T("The bundled AI was started but did not respond.");
    }

    /// <summary>Model to download: the 7B one only with spare memory and disk; otherwise the 3B one; with no space, none.</summary>
    public static string? ChooseModel(long totalMemoryBytes, long freeDiskBytes) =>
        totalMemoryBytes >= 15L * 1024 * 1024 * 1024 && freeDiskBytes >= 15 * GB ? MediumModel
        : freeDiskBytes >= 4 * GB ? SmallModel
        : null;

    /// <summary>Path of the installed ollama.exe, or null.</summary>
    public string? FindOllama()
    {
        string[] candidates =
        [
            Path.Combine(env.LocalAppData, "Programs", "Ollama", "ollama.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ollama", "ollama.exe"),
        ];
        return candidates.FirstOrDefault(runner.Exists) ?? (runner.Exists("ollama") ? "ollama" : null);
    }

    private void Start(string exe)
    {
        // The tray app starts the server and registers itself to open with Windows: it is ready next time.
        var tray = Path.IsPathRooted(exe) ? Path.Combine(Path.GetDirectoryName(exe)!, "ollama app.exe") : null;
        if (tray is not null && runner.Exists(tray))
        {
            runner.StartDetached(tray, "");
        }
        else
        {
            runner.StartDetached(exe, "serve");
        }
    }

    private async Task<bool> WaitRunningAsync(TimeSpan limit, CancellationToken ct)
    {
        var until = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < until)
        {
            if (await client.IsRunningAsync(ct).ConfigureAwait(false))
            {
                return true;
            }
            await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
        return false;
    }

    /// <summary>Installs through winget (which checks the package hash); without winget, downloads the official installer and only runs it if the
    /// digital signature is valid and from Ollama. Returns the reason for failure, or null.</summary>
    private async Task<string?> InstallAsync(IProgress<AiSetupProgress>? progress, CancellationToken ct)
    {
        progress?.Report(new(AiSetupStage.Installing, L.T("Installing the local AI (Ollama), just once...")));
        if (runner.Exists("winget"))
        {
            var r = await runner.RunAsync("winget",
                "install --id Ollama.Ollama --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
                TimeSpan.FromMinutes(20), ct).ConfigureAwait(false);
            if (FindOllama() is not null)
            {
                return null;
            }
            progress?.Report(new(AiSetupStage.Installing, r.TimedOut ? L.T("winget took too long; trying the official installer...") : L.T("Trying the official installer...")));
        }
        return await InstallFromSiteAsync(progress, ct).ConfigureAwait(false);
    }

    private async Task<string?> InstallFromSiteAsync(IProgress<AiSetupProgress>? progress, CancellationToken ct)
    {
        var dir = Path.Combine(Path.GetTempPath(), "Overtune");
        Directory.CreateDirectory(dir);
        var setup = Path.Combine(dir, "OllamaSetup.exe");
        try
        {
            using (var response = await http.GetAsync(InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    return L.F("Could not download Ollama ({0}). Check your internet connection.", (int)response.StatusCode);
                }
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var target = File.Create(setup);
                var buffer = new byte[1 << 20];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    done += read;
                    if (total > 0)
                    {
                        var f = (double)done / total;
                        progress?.Report(new(AiSetupStage.Installing, L.F("Downloading Ollama... {0:P0}", f), f));
                    }
                }
            }

            var signature = await runner.RunAsync("powershell.exe",
                "-NoProfile -NonInteractive -Command \"$s = Get-AuthenticodeSignature -LiteralPath '" + setup + "'; "
                + "Write-Output ($s.Status.ToString() + '|' + $s.SignerCertificate.Subject)\"",
                TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
            if (!IsTrustedSignature(signature.Output))
            {
                return L.T("The downloaded installer does not have Ollama's digital signature. It was not run.");
            }

            progress?.Report(new(AiSetupStage.Installing, L.T("Installing Ollama...")));
            var install = await runner.RunAsync(setup, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", TimeSpan.FromMinutes(15), ct).ConfigureAwait(false);
            return install.Ok ? null : L.F("The Ollama installer finished with an error ({0}).", install.ExitCode);
        }
        catch (HttpRequestException)
        {
            return L.T("No internet to download Ollama. The analysis goes on with the rules only.");
        }
        catch (IOException e)
        {
            return L.F("Could not save the installer: {0}", e.Message);
        }
        finally
        {
            try
            {
                File.Delete(setup);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // It stays in %TEMP%; the next cleanup takes it.
            }
        }
    }

    /// <summary>"Valid|CN=Ollama Inc., O=Ollama Inc., ..." → true.</summary>
    internal static bool IsTrustedSignature(string output)
    {
        var line = output.Trim();
        var bar = line.IndexOf('|', StringComparison.Ordinal);
        return bar > 0
            && line[..bar].Equals("Valid", StringComparison.OrdinalIgnoreCase)
            && line[(bar + 1)..].StartsWith("CN=Ollama Inc.,", StringComparison.Ordinal);
    }

    private static AiSetupResult Unavailable(IProgress<AiSetupProgress>? progress, string message)
    {
        progress?.Report(new(AiSetupStage.Unavailable, message));
        return new AiSetupResult(false, null, message);
    }

    // In portable mode models land on the stick, so its free space is what counts.
    private long FreeBytes() => FileOps.FreeSpace(portable?.Bundled?.ModelsDir ?? env.SystemDrive);

    private static long TotalMemory() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
}
