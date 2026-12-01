using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Overtune.Core;
using Overtune.Core.Ai;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Desktop.ViewModels;

/// <summary>Local AI that sets itself up: on startup it installs Ollama, starts it and downloads the model if missing.</summary>
public sealed partial class MainViewModel
{
    private bool aiSetupRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAiSetup), nameof(AiSetupFailed))]
    private bool aiSetupBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAiSetup), nameof(AiSetupFailed))]
    private bool aiReady;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAiSetup), nameof(AiSetupFailed))]
    private string aiSetupText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AiSetupHasFraction), nameof(AiSetupValue))]
    private double? aiSetupFraction;

    /// <summary>Strip on the overview page: shown while preparing and when setup failed; hidden once the AI is ready.</summary>
    public bool ShowAiSetup => UseAi && !AiReady && (AiSetupBusy || AiSetupText.Length > 0);

    public bool AiSetupFailed => !AiSetupBusy && !AiReady && AiSetupText.Length > 0;

    public bool AiSetupHasFraction => AiSetupFraction is not null;

    public double AiSetupValue => AiSetupFraction ?? 0;

    partial void OnUseAiChanged(bool value) => OnPropertyChanged(nameof(ShowAiSetup));

    [RelayCommand]
    private void RetryAiSetup() => StartAiSetup();

    /// <summary>Runs in the background; scanning does not wait for it (without a ready AI, only the rules apply).</summary>
    private void StartAiSetup()
    {
        if (aiSetupRunning || !Settings.UseAi)
        {
            return;
        }
        aiSetupRunning = true;
        AiSetupBusy = true;
        _ = Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                var setup = new OllamaSetup(new OllamaClient(http, PortableAi.UrlFor(Settings.OllamaUrl)), http, runner ?? new CommandRunner(), env, PortableAi.Current);
                var result = await setup.EnsureReadyAsync(Settings.Model, allowDownloads: true,
                    new SyncProgress<AiSetupProgress>(p => Ui(() => ShowAiProgress(p))), CancellationToken.None).ConfigureAwait(false);
                Ui(() => AiReady = result.Ready);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                or System.ComponentModel.Win32Exception or HttpRequestException)
            {
                Ui(() => ShowAiProgress(new AiSetupProgress(AiSetupStage.Unavailable, L.F("Could not set up the AI: {0}", e.Message))));
            }
            finally
            {
                Ui(() =>
                {
                    aiSetupRunning = false;
                    AiSetupBusy = false;
                });
            }
        });
    }

    internal void ShowAiProgress(AiSetupProgress p)
    {
        AiSetupText = p.Message;
        AiSetupFraction = p.Stage == AiSetupStage.DownloadingModel || p.Stage == AiSetupStage.Installing ? p.Fraction : null;
        AiSetupBusy = p.Stage is not (AiSetupStage.Ready or AiSetupStage.Unavailable);
        AiReady = p.Stage == AiSetupStage.Ready;
    }
}
