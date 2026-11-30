using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Tweaks;

/// <summary>The tweaks the app offers: Windows settings that can be undone (registry values, power plans and the start
/// type of services Windows runs fine without). The ones with a real trade-off are <see cref="Tweak.Careful"/> and say
/// so. Left out on purpose: timer and boot (BCD) hacks, processor security mitigations, Defender, Windows Update and
/// anything that only moves a benchmark number.</summary>
public static class TweakCatalog
{
    public const string Recommended = "recommended";
    public const string Gaming = "gaming";
    public const string Privacy = "privacy";

    public static readonly string[] PresetIds = [Recommended, Gaming, Privacy];

    private const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string SystemProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string GameTask = SystemProfile + @"\Tasks\Games";
    private const string Fse = @"System\GameConfigStore";

    private static RegSetting User(string key, string name, RegValue target, RegValue? standard) => new(RegHive.CurrentUser, key, name, target, standard);

    private static RegSetting Machine(string key, string name, RegValue target, RegValue? standard) => new(RegHive.LocalMachine, key, name, target, standard);

    private static RegSetting Off(string key, string name) => User(key, name, RegValue.Dword(0), RegValue.Dword(1));

    /// <summary>A service set to Disabled; <paramref name="start"/> is its Windows default (2 automatic, 3 manual).
    /// Skipped when the service does not exist on this PC.</summary>
    private static RegSetting Service(string name, int start) =>
        Machine(@"SYSTEM\CurrentControlSet\Services\" + name, "Start", RegValue.Dword(4), RegValue.Dword(start)) with { MustExist = true };

    /// <summary>All tweaks, texts in the current language.</summary>
    public static IReadOnlyList<Tweak> All() =>
    [
        // Games
        new("game-mode", TweakCategory.Games, L.T("Game Mode"),
            L.T("Prioritizes the game and holds back updates and notifications while you play."),
            TweakEffect.Now, [User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", RegValue.Dword(1), RegValue.Dword(1))])
        { Presets = [Recommended, Gaming] },
        new("game-capture-off", TweakCategory.Games, L.T("Turn off game recording"),
            L.T("Stops background game capture. Win+Alt+R stops recording."),
            TweakEffect.Now,
            [
                Off(@"System\GameConfigStore", "GameDVR_Enabled"),
                User(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", RegValue.Dword(0), null),
            ])
        { Presets = [Gaming] },
        new("power-plan", TweakCategory.Games, L.T("High performance power plan"),
            L.T("The processor stays at full speed. On a laptop: less battery, more heat."),
            TweakEffect.Now, [])
        { PowerScheme = TweakService.HighPerformanceScheme, AvoidOnBattery = true, Presets = [Gaming] },
        new("mouse-precision-off", TweakCategory.Games, L.T("Turn off mouse acceleration"),
            L.T("The pointer moves the same distance at any mouse speed. More consistent aim."),
            TweakEffect.SignOut,
            [
                User(@"Control Panel\Mouse", "MouseSpeed", RegValue.Text("0"), RegValue.Text("1")),
                User(@"Control Panel\Mouse", "MouseThreshold1", RegValue.Text("0"), RegValue.Text("6")),
                User(@"Control Panel\Mouse", "MouseThreshold2", RegValue.Text("0"), RegValue.Text("10")),
            ])
        { Presets = [Gaming] },
        new("gpu-scheduling", TweakCategory.Games, L.T("Hardware-accelerated GPU scheduling"),
            L.T("The graphics card manages its own memory; can lower latency. Needs a recent card and driver. Causes stutter on some PCs."),
            TweakEffect.Restart, [Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", RegValue.Dword(2), null)])
        { Careful = true },
        new("ultimate-power", TweakCategory.Games, L.T("Ultimate Performance power plan"),
            L.T("The processor and disks never idle, so there is no wake-up delay. More power and heat, even when idle."),
            TweakEffect.Now, [])
        { PowerScheme = TweakService.UltimatePerformanceScheme, AvoidOnBattery = true, Careful = true },
        new("game-priority", TweakCategory.Games, L.T("Give games more processor time"),
            L.T("The multimedia scheduler puts games first and reserves less for background tasks."),
            TweakEffect.Restart,
            [
                Machine(SystemProfile, "SystemResponsiveness", RegValue.Dword(10), RegValue.Dword(20)),
                Machine(GameTask, "Priority", RegValue.Dword(6), RegValue.Dword(2)),
                Machine(GameTask, "Scheduling Category", RegValue.Text("High"), RegValue.Text("Medium")),
                Machine(GameTask, "SFIO Priority", RegValue.Text("High"), RegValue.Text("Normal")),
            ])
        { Presets = [Gaming] },
        new("network-throttling-off", TweakCategory.Games, L.T("Turn off network throttling"),
            L.T("Removes the network limit Windows applies while audio or video plays."),
            TweakEffect.Restart, [Machine(SystemProfile, "NetworkThrottlingIndex", RegValue.Dword(-1), RegValue.Dword(10))])
        { Presets = [Gaming] },
        new("foreground-boost", TweakCategory.Games, L.T("Favor the app in front"),
            L.T("The active window gets more processor time than background programs."),
            TweakEffect.Now, [Machine(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", RegValue.Dword(38), RegValue.Dword(2))])
        { Presets = [Gaming] },
        new("power-throttling-off", TweakCategory.Games, L.T("Turn off power throttling"),
            L.T("Windows stops slowing down apps it considers background. Uses more battery."),
            TweakEffect.Restart, [Machine(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", RegValue.Dword(1), null)])
        { AvoidOnBattery = true, Presets = [Gaming] },
        new("fullscreen-optimizations-off", TweakCategory.Games, L.T("Turn off fullscreen optimizations"),
            L.T("Full screen games use exclusive mode. Can help older games; newer ones gain nothing and Auto HDR stops working."),
            TweakEffect.Now,
            [
                User(Fse, "GameDVR_FSEBehaviorMode", RegValue.Dword(2), RegValue.Dword(0)),
                User(Fse, "GameDVR_HonorUserFSEBehaviorMode", RegValue.Dword(1), null),
                User(Fse, "GameDVR_DXGIHonorFSEWindowsCompatible", RegValue.Dword(1), null),
            ])
        { Careful = true },
        new("game-bar-controller-off", TweakCategory.Games, L.T("Xbox button does not open the Game Bar"),
            L.T("The controller's Xbox button stops opening the Game Bar."),
            TweakEffect.Now, [Off(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled")])
        { Presets = [Gaming] },
        new("memory-integrity-off", TweakCategory.Games, L.T("Turn off memory integrity"),
            L.T("Core isolation off: more FPS, less protection against malicious drivers."),
            TweakEffect.Restart,
            [Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", RegValue.Dword(0), null)])
        { Careful = true },

        // Responsiveness
        new("startup-delay-off", TweakCategory.Responsiveness, L.T("Open startup apps without waiting"),
            L.T("Removes the 10-second wait before startup apps open."),
            TweakEffect.SignOut,
            [User(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", RegValue.Dword(0), null)])
        { Presets = [Recommended, Gaming] },
        new("menu-delay", TweakCategory.Responsiveness, L.T("Faster menus"),
            L.T("Submenus open in 0.1 s instead of 0.4 s."),
            TweakEffect.SignOut, [User(@"Control Panel\Desktop", "MenuShowDelay", RegValue.Text("100"), RegValue.Text("400"))])
        { Presets = [Recommended] },
        new("transparency-off", TweakCategory.Responsiveness, L.T("Turn off transparency"),
            L.T("Removes the see-through effect from the taskbar, Start and windows."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency")])
        { Presets = [Gaming] },
        new("animations-off", TweakCategory.Responsiveness, L.T("Turn off window animations"),
            L.T("Windows open, minimize and close without animation."),
            TweakEffect.SignOut, [User(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", RegValue.Text("0"), RegValue.Text("1"))])
        { Presets = [Gaming] },
        new("fast-startup-off", TweakCategory.Responsiveness, L.T("Turn off fast startup"),
            L.T("Shut down really shuts down: clears driver problems, helps dual boot. Startup takes a few seconds longer."),
            TweakEffect.Now,
            [Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", RegValue.Dword(0), RegValue.Dword(1))])
        { Careful = true },
        new("background-apps-off", TweakCategory.Responsiveness, L.T("Stop Store apps running in the background"),
            L.T("Saves memory and battery. Mail, Phone Link and Teams stop notifying while closed."),
            TweakEffect.SignOut,
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", RegValue.Dword(2), null)])
        { Careful = true },
        new("taskbar-animations-off", TweakCategory.Responsiveness, L.T("Turn off taskbar animations"),
            L.T("Taskbar buttons and thumbnails appear without animation."),
            TweakEffect.SignOut, [Off(Advanced, "TaskbarAnimations")])
        { Presets = [Gaming] },
        new("key-repeat", TweakCategory.Responsiveness, L.T("Faster key repeat"),
            L.T("A held key repeats after 0.25 s instead of 0.5 s."),
            TweakEffect.SignOut, [User(@"Control Panel\Keyboard", "KeyboardDelay", RegValue.Text("0"), RegValue.Text("1"))])
        { Presets = [Gaming] },
        new("edge-background-off", TweakCategory.Responsiveness, L.T("Stop Edge running in the background"),
            L.T("Edge stops starting with Windows and running after close. Opens a bit slower; its settings show \"managed by your organization\"."),
            TweakEffect.Now,
            [
                Machine(@"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", RegValue.Dword(0), null),
                Machine(@"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", RegValue.Dword(0), null),
            ])
        { Presets = [Recommended] },

        // Privacy
        new("advertising-id-off", TweakCategory.Privacy, L.T("Turn off the advertising ID"),
            L.T("Apps cannot use your ad ID for personalized ads."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled")])
        { Presets = [Recommended, Privacy] },
        new("tailored-off", TweakCategory.Privacy, L.T("Turn off tailored experiences"),
            L.T("Microsoft stops using your diagnostic data for tips, ads and recommendations."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled")])
        { Presets = [Recommended, Privacy] },
        new("diagnostic-data-required", TweakCategory.Privacy, L.T("Send only required diagnostic data"),
            L.T("Sends only the diagnostic data Windows requires. Insider builds need optional data."),
            TweakEffect.Now, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", RegValue.Dword(1), null)])
        { Presets = [Privacy] },
        new("activity-history-off", TweakCategory.Privacy, L.T("Turn off activity history"),
            L.T("Stops recording the apps, files and sites you open, on the PC and in your Microsoft account."),
            TweakEffect.Now,
            [
                Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", RegValue.Dword(0), null),
                Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", RegValue.Dword(0), null),
            ])
        { Presets = [Privacy] },
        new("web-search-off", TweakCategory.Privacy, L.T("Search only this PC from Start"),
            L.T("Start search stops sending what you type to Bing and showing web results."),
            TweakEffect.SignOut, [User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", RegValue.Dword(1), null)])
        { Presets = [Privacy] },
        new("feedback-off", TweakCategory.Privacy, L.T("Stop feedback requests"),
            L.T("Windows stops asking for ratings and feedback."),
            TweakEffect.Now, [User(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", RegValue.Dword(0), null)])
        { Presets = [Recommended, Privacy] },
        new("inking-typing-off", TweakCategory.Privacy, L.T("Stop learning from your typing and handwriting"),
            L.T("Stops collecting what you type and handwrite. Typing suggestions get less personal."),
            TweakEffect.SignOut,
            [
                User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", RegValue.Dword(1), RegValue.Dword(0)),
                User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", RegValue.Dword(1), RegValue.Dword(0)),
                User(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", RegValue.Dword(0), RegValue.Dword(1)),
                User(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", RegValue.Dword(0), null),
            ])
        { Presets = [Privacy] },
        new("online-speech-off", TweakCategory.Privacy, L.T("Turn off online speech recognition"),
            L.T("Your voice is no longer sent to Microsoft. Voice typing and dictation stop in most apps."),
            TweakEffect.Now, [User(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", RegValue.Dword(0), null)])
        { Presets = [Privacy] },
        new("app-tracking-off", TweakCategory.Privacy, L.T("Stop tracking the apps you open"),
            L.T("Stops recording which apps you open. Start no longer lists your most used apps."),
            TweakEffect.SignOut, [Off(Advanced, "Start_TrackProgs")])
        { Presets = [Privacy] },
        new("delivery-optimization-off", TweakCategory.Privacy, L.T("Download updates only from Microsoft"),
            L.T("Stops sharing updates with other PCs, which uses your upload. Updates still come from Microsoft."),
            TweakEffect.Now, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", RegValue.Dword(0), null)])
        { Presets = [Recommended, Privacy] },

        // Windows
        new("show-file-extensions", TweakCategory.Windows, L.T("Show file extensions"),
            L.T("Shows names like \"invoice.pdf.exe\" in full, exposing disguised programs."),
            TweakEffect.Now, [User(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", RegValue.Dword(0), RegValue.Dword(1))])
        { Presets = [Recommended] },
        new("suggestions-off", TweakCategory.Windows, L.T("Turn off tips and suggestions"),
            L.T("No more suggested apps in Start, promotions in Settings and \"get even more out of Windows\" screens."),
            TweakEffect.Now,
            [
                Off(Cdm, "SubscribedContent-338388Enabled"),
                Off(Cdm, "SubscribedContent-338389Enabled"),
                Off(Cdm, "SubscribedContent-338393Enabled"),
                Off(Cdm, "SubscribedContent-353694Enabled"),
                Off(Cdm, "SubscribedContent-353696Enabled"),
                Off(Cdm, "SystemPaneSuggestionsEnabled"),
                Off(Cdm, "SoftLandingEnabled"),
            ])
        { Presets = [Recommended, Privacy] },
        new("lock-screen-tips-off", TweakCategory.Windows, L.T("Turn off lock screen tips"),
            L.T("No fun facts, tips or ads on the lock screen."),
            TweakEffect.Now, [Off(Cdm, "RotatingLockScreenOverlayEnabled"), Off(Cdm, "SubscribedContent-338387Enabled")])
        { Presets = [Recommended] },
        new("auto-install-apps-off", TweakCategory.Windows, L.T("Stop apps installing on their own"),
            L.T("Windows stops adding suggested apps and games to Start. Installed apps stay."),
            TweakEffect.Now, [Off(Cdm, "SilentInstalledAppsEnabled"), Off(Cdm, "OemPreInstalledAppsEnabled"), Off(Cdm, "PreInstalledAppsEnabled")])
        { Presets = [Recommended] },
        new("copilot-off", TweakCategory.Windows, L.T("Turn off Copilot in Windows"),
            L.T("Removes the Copilot button and Win+C. The newer Copilot app ignores this; remove it in Remove apps."),
            TweakEffect.SignOut, [User(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", RegValue.Dword(1), null)])
        { Presets = [Recommended] },
        new("recall-off", TweakCategory.Windows, L.T("Turn off Recall"),
            L.T("Windows stops taking snapshots of your screen. Only Copilot+ PCs have Recall."),
            TweakEffect.Restart, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", RegValue.Dword(1), null)])
        { Presets = [Recommended, Privacy] },
        new("widgets-off", TweakCategory.Windows, L.T("Turn off Widgets"),
            L.T("Removes the news and weather board from the taskbar, and its background memory use."),
            TweakEffect.SignOut, [Machine(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", RegValue.Dword(0), null)])
        { Presets = [Recommended] },
        new("start-recommendations-off", TweakCategory.Windows, L.T("Turn off recommendations in Start"),
            L.T("Start stops recommending Store apps and tips."),
            TweakEffect.Now, [Off(Advanced, "Start_IrisRecommendations")])
        { Presets = [Recommended] },
        new("setup-nags-off", TweakCategory.Windows, L.T("Stop the finish setting up screens"),
            L.T("No full screen pages after updates pushing a Microsoft account, OneDrive and Microsoft 365."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled")])
        { Presets = [Recommended] },

        // Services
        new("telemetry-service-off", TweakCategory.Services, L.T("Turn off the telemetry service"),
            L.T("Disables DiagTrack, which sends diagnostic data to Microsoft and always runs."),
            TweakEffect.Restart, [Service("DiagTrack", 2), Service("dmwappushservice", 3)])
        { Presets = [Privacy] },
        new("maps-service-off", TweakCategory.Services, L.T("Turn off the maps download service"),
            L.T("Disables offline map updates. Maps still works online."),
            TweakEffect.Restart, [Service("MapsBroker", 2)])
        { Presets = [Recommended] },
        new("retail-demo-off", TweakCategory.Services, L.T("Turn off the store demo service"),
            L.T("Disables the service used only by PCs on display in shops."),
            TweakEffect.Restart, [Service("RetailDemo", 3)])
        { Presets = [Recommended] },
        new("sysmain-off", TweakCategory.Services, L.T("Turn off SysMain (Superfetch)"),
            L.T("Stops preloading frequent apps into memory. Frees memory and disk; on an HDD apps start slower."),
            TweakEffect.Restart, [Service("SysMain", 2)])
        { Careful = true },
        new("search-index-off", TweakCategory.Services, L.T("Turn off search indexing"),
            L.T("Stops indexing files in the background. Search in Start, File Explorer and Outlook gets much slower."),
            TweakEffect.Restart, [Service("WSearch", 2)])
        { Careful = true },
        new("xbox-services-off", TweakCategory.Services, L.T("Turn off Xbox services"),
            L.T("Disables Xbox sign-in, cloud saves and networking. Xbox app, Game Pass and Xbox Live games stop working."),
            TweakEffect.Restart, [Service("XblAuthManager", 3), Service("XblGameSave", 3), Service("XboxNetApiSvc", 3)])
        { Careful = true },
        new("print-spooler-off", TweakCategory.Services, L.T("Turn off printing"),
            L.T("Disables the Print Spooler. No printing, not even to PDF."),
            TweakEffect.Restart, [Service("Spooler", 2)])
        { Careful = true },
    ];

    public static string CategoryTitle(TweakCategory category) => category switch
    {
        TweakCategory.Games => L.T("Games"),
        TweakCategory.Responsiveness => L.T("Speed and responsiveness"),
        TweakCategory.Privacy => L.T("Privacy"),
        TweakCategory.Services => L.T("Background services"),
        _ => L.T("Windows annoyances"),
    };

    public static string PresetTitle(string preset) => preset switch
    {
        Recommended => L.T("Recommended"),
        Gaming => L.T("Gaming"),
        _ => L.T("Privacy"),
    };

    /// <summary>The tweaks of a preset for this PC: Careful ones never, battery-hungry ones not on a laptop.</summary>
    public static IReadOnlyList<Tweak> Preset(IEnumerable<Tweak> tweaks, string preset, bool hasBattery) =>
        [.. tweaks.Where(t => t.Presets.Contains(preset) && !t.Careful && !(hasBattery && t.AvoidOnBattery))];
}
