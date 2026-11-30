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
            L.T("Windows gives the game priority and holds back updates and notifications while you play."),
            TweakEffect.Now, [User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", RegValue.Dword(1), RegValue.Dword(1))])
        { Presets = [Recommended, Gaming] },
        new("game-capture-off", TweakCategory.Games, L.T("Turn off game recording"),
            L.T("Stops the Game Bar from capturing games in the background, which costs some performance. Win+Alt+R recording stops working."),
            TweakEffect.Now,
            [
                Off(@"System\GameConfigStore", "GameDVR_Enabled"),
                User(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", RegValue.Dword(0), null),
            ])
        { Presets = [Gaming] },
        new("power-plan", TweakCategory.Games, L.T("High performance power plan"),
            L.T("The processor stays at full speed instead of slowing down to save energy. On a laptop it drains the battery faster and runs warmer."),
            TweakEffect.Now, [])
        { PowerScheme = TweakService.HighPerformanceScheme, AvoidOnBattery = true, Presets = [Gaming] },
        new("mouse-precision-off", TweakCategory.Games, L.T("Turn off mouse acceleration"),
            L.T("The pointer moves the same distance however fast you move the mouse (\"Enhance pointer precision\" off). Aiming becomes consistent."),
            TweakEffect.SignOut,
            [
                User(@"Control Panel\Mouse", "MouseSpeed", RegValue.Text("0"), RegValue.Text("1")),
                User(@"Control Panel\Mouse", "MouseThreshold1", RegValue.Text("0"), RegValue.Text("6")),
                User(@"Control Panel\Mouse", "MouseThreshold2", RegValue.Text("0"), RegValue.Text("10")),
            ])
        { Presets = [Gaming] },
        new("gpu-scheduling", TweakCategory.Games, L.T("Hardware-accelerated GPU scheduling"),
            L.T("The graphics card manages its own memory, which can lower latency in games. Needs a recent graphics card and driver; on some PCs it causes stutter, so test it."),
            TweakEffect.Restart, [Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", RegValue.Dword(2), null)])
        { Careful = true },
        new("ultimate-power", TweakCategory.Games, L.T("Ultimate Performance power plan"),
            L.T("Goes further than High performance: the processor and disks never idle down, which removes small delays when they wake up. Uses noticeably more power and heat, even when the PC does nothing."),
            TweakEffect.Now, [])
        { PowerScheme = TweakService.UltimatePerformanceScheme, AvoidOnBattery = true, Careful = true },
        new("game-priority", TweakCategory.Games, L.T("Give games more processor time"),
            L.T("Tells the Windows multimedia scheduler to put games first and keep less in reserve for background tasks."),
            TweakEffect.Restart,
            [
                Machine(SystemProfile, "SystemResponsiveness", RegValue.Dword(10), RegValue.Dword(20)),
                Machine(GameTask, "Priority", RegValue.Dword(6), RegValue.Dword(2)),
                Machine(GameTask, "Scheduling Category", RegValue.Text("High"), RegValue.Text("Medium")),
                Machine(GameTask, "SFIO Priority", RegValue.Text("High"), RegValue.Text("Normal")),
            ])
        { Presets = [Gaming] },
        new("network-throttling-off", TweakCategory.Games, L.T("Turn off network throttling"),
            L.T("Windows stops limiting network traffic while sound or video plays, which can smooth online games and downloads during a call."),
            TweakEffect.Restart, [Machine(SystemProfile, "NetworkThrottlingIndex", RegValue.Dword(-1), RegValue.Dword(10))])
        { Presets = [Gaming] },
        new("foreground-boost", TweakCategory.Games, L.T("Favor the app in front"),
            L.T("The window you are using gets longer and more frequent turns on the processor than programs in the background."),
            TweakEffect.Now, [Machine(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", RegValue.Dword(38), RegValue.Dword(2))])
        { Presets = [Gaming] },
        new("power-throttling-off", TweakCategory.Games, L.T("Turn off power throttling"),
            L.T("Windows stops slowing down programs it thinks are in the background to save energy, which some games and streaming apps are wrongly treated as."),
            TweakEffect.Restart, [Machine(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", RegValue.Dword(1), null)])
        { AvoidOnBattery = true, Presets = [Gaming] },
        new("fullscreen-optimizations-off", TweakCategory.Games, L.T("Turn off fullscreen optimizations"),
            L.T("Full screen games run in true exclusive mode. Some older games gain smoothness and lower input lag; on Windows 11 most games run as well or better with the optimizations, and Auto HDR needs them."),
            TweakEffect.Now,
            [
                User(Fse, "GameDVR_FSEBehaviorMode", RegValue.Dword(2), RegValue.Dword(0)),
                User(Fse, "GameDVR_HonorUserFSEBehaviorMode", RegValue.Dword(1), null),
                User(Fse, "GameDVR_DXGIHonorFSEWindowsCompatible", RegValue.Dword(1), null),
            ])
        { Careful = true },
        new("game-bar-controller-off", TweakCategory.Games, L.T("Xbox button does not open the Game Bar"),
            L.T("Pressing the Xbox button on a controller no longer opens the Game Bar over the game."),
            TweakEffect.Now, [Off(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled")])
        { Presets = [Gaming] },
        new("memory-integrity-off", TweakCategory.Games, L.T("Turn off memory integrity"),
            L.T("Memory integrity (Core isolation) costs some performance in games, and Microsoft suggests turning it off for gaming. It also blocks malicious drivers, so the PC becomes less protected against them."),
            TweakEffect.Restart,
            [Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", RegValue.Dword(0), null)])
        { Careful = true },

        // Responsiveness
        new("startup-delay-off", TweakCategory.Responsiveness, L.T("Open startup apps without waiting"),
            L.T("Windows waits about 10 seconds before opening the apps that start with it. This removes the wait."),
            TweakEffect.SignOut,
            [User(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", RegValue.Dword(0), null)])
        { Presets = [Recommended, Gaming] },
        new("menu-delay", TweakCategory.Responsiveness, L.T("Faster menus"),
            L.T("Submenus open after 0.1 second instead of 0.4."),
            TweakEffect.SignOut, [User(@"Control Panel\Desktop", "MenuShowDelay", RegValue.Text("100"), RegValue.Text("400"))])
        { Presets = [Recommended] },
        new("transparency-off", TweakCategory.Responsiveness, L.T("Turn off transparency"),
            L.T("The taskbar, Start and windows lose the see-through effect. Helps on older or weaker graphics."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency")])
        { Presets = [Gaming] },
        new("animations-off", TweakCategory.Responsiveness, L.T("Turn off window animations"),
            L.T("Windows open, minimize and close at once instead of animating."),
            TweakEffect.SignOut, [User(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", RegValue.Text("0"), RegValue.Text("1"))])
        { Presets = [Gaming] },
        new("fast-startup-off", TweakCategory.Responsiveness, L.T("Turn off fast startup"),
            L.T("Shutting down then really shuts down, which clears driver problems and helps when two systems share the PC. The PC takes a few seconds longer to start."),
            TweakEffect.Now,
            [Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", RegValue.Dword(0), RegValue.Dword(1))])
        { Careful = true },
        new("background-apps-off", TweakCategory.Responsiveness, L.T("Stop Store apps running in the background"),
            L.T("Saves memory and battery. Apps such as Mail, Phone Link and Teams stop getting notifications while closed."),
            TweakEffect.SignOut,
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", RegValue.Dword(2), null)])
        { Careful = true },
        new("taskbar-animations-off", TweakCategory.Responsiveness, L.T("Turn off taskbar animations"),
            L.T("Taskbar buttons and thumbnails appear at once."),
            TweakEffect.SignOut, [Off(Advanced, "TaskbarAnimations")])
        { Presets = [Gaming] },
        new("key-repeat", TweakCategory.Responsiveness, L.T("Faster key repeat"),
            L.T("Holding a key starts repeating it after a quarter of a second instead of half."),
            TweakEffect.SignOut, [User(@"Control Panel\Keyboard", "KeyboardDelay", RegValue.Text("0"), RegValue.Text("1"))])
        { Presets = [Gaming] },
        new("edge-background-off", TweakCategory.Responsiveness, L.T("Stop Edge running in the background"),
            L.T("Edge no longer starts with Windows or keeps running after you close it, which saves memory. It opens a little slower, and its settings say it is managed by your organization."),
            TweakEffect.Now,
            [
                Machine(@"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", RegValue.Dword(0), null),
                Machine(@"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", RegValue.Dword(0), null),
            ])
        { Presets = [Recommended] },

        // Privacy
        new("advertising-id-off", TweakCategory.Privacy, L.T("Turn off the advertising ID"),
            L.T("Apps can no longer use an ID tied to you to show personalized ads."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled")])
        { Presets = [Recommended, Privacy] },
        new("tailored-off", TweakCategory.Privacy, L.T("Turn off tailored experiences"),
            L.T("Microsoft stops using your diagnostic data for tips, ads and recommendations."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled")])
        { Presets = [Recommended, Privacy] },
        new("diagnostic-data-required", TweakCategory.Privacy, L.T("Send only required diagnostic data"),
            L.T("Windows sends only what it needs to stay secure and up to date. Windows Insider builds need optional data, so leave this off there."),
            TweakEffect.Now, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", RegValue.Dword(1), null)])
        { Presets = [Privacy] },
        new("activity-history-off", TweakCategory.Privacy, L.T("Turn off activity history"),
            L.T("Windows stops recording the apps, files and sites you open, on this PC and in your Microsoft account."),
            TweakEffect.Now,
            [
                Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", RegValue.Dword(0), null),
                Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", RegValue.Dword(0), null),
            ])
        { Presets = [Privacy] },
        new("web-search-off", TweakCategory.Privacy, L.T("Search only this PC from Start"),
            L.T("What you type in Start is no longer sent to Bing, and web results stop showing up."),
            TweakEffect.SignOut, [User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", RegValue.Dword(1), null)])
        { Presets = [Privacy] },
        new("feedback-off", TweakCategory.Privacy, L.T("Stop feedback requests"),
            L.T("Windows stops asking you to rate it and send feedback."),
            TweakEffect.Now, [User(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", RegValue.Dword(0), null)])
        { Presets = [Recommended, Privacy] },
        new("inking-typing-off", TweakCategory.Privacy, L.T("Stop learning from your typing and handwriting"),
            L.T("Windows stops collecting what you type and write to build a personal dictionary. Suggestions while typing become less personal."),
            TweakEffect.SignOut,
            [
                User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", RegValue.Dword(1), RegValue.Dword(0)),
                User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", RegValue.Dword(1), RegValue.Dword(0)),
                User(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", RegValue.Dword(0), RegValue.Dword(1)),
                User(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", RegValue.Dword(0), null),
            ])
        { Presets = [Privacy] },
        new("online-speech-off", TweakCategory.Privacy, L.T("Turn off online speech recognition"),
            L.T("Your voice is no longer sent to Microsoft to be recognized. Voice typing and dictation stop working in most apps."),
            TweakEffect.Now, [User(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", RegValue.Dword(0), null)])
        { Presets = [Privacy] },
        new("app-tracking-off", TweakCategory.Privacy, L.T("Stop tracking the apps you open"),
            L.T("Windows stops recording which apps you start. Start and search no longer list your most used apps."),
            TweakEffect.SignOut, [Off(Advanced, "Start_TrackProgs")])
        { Presets = [Privacy] },
        new("delivery-optimization-off", TweakCategory.Privacy, L.T("Download updates only from Microsoft"),
            L.T("Windows stops sharing updates with other PCs on your network and the internet, which uses your upload. Updates still arrive from Microsoft."),
            TweakEffect.Now, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", RegValue.Dword(0), null)])
        { Presets = [Recommended, Privacy] },

        // Windows
        new("show-file-extensions", TweakCategory.Windows, L.T("Show file extensions"),
            L.T("File Explorer shows names like \"invoice.pdf.exe\" in full, so a disguised program stands out."),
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
            L.T("The lock screen stops showing fun facts, tips and ads."),
            TweakEffect.Now, [Off(Cdm, "RotatingLockScreenOverlayEnabled"), Off(Cdm, "SubscribedContent-338387Enabled")])
        { Presets = [Recommended] },
        new("auto-install-apps-off", TweakCategory.Windows, L.T("Stop apps installing on their own"),
            L.T("Windows stops adding suggested apps and games (often trials) to Start without asking. Apps already installed stay."),
            TweakEffect.Now, [Off(Cdm, "SilentInstalledAppsEnabled"), Off(Cdm, "OemPreInstalledAppsEnabled"), Off(Cdm, "PreInstalledAppsEnabled")])
        { Presets = [Recommended] },
        new("copilot-off", TweakCategory.Windows, L.T("Turn off Copilot in Windows"),
            L.T("Removes the Copilot button and Win+C. The newer Copilot app ignores this setting; remove it on the Remove apps page."),
            TweakEffect.SignOut, [User(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", RegValue.Dword(1), null)])
        { Presets = [Recommended] },
        new("recall-off", TweakCategory.Windows, L.T("Turn off Recall"),
            L.T("Windows does not take snapshots of your screen to search later. Only Copilot+ PCs have Recall; elsewhere this changes nothing."),
            TweakEffect.Restart, [Machine(@"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", RegValue.Dword(1), null)])
        { Presets = [Recommended, Privacy] },
        new("widgets-off", TweakCategory.Windows, L.T("Turn off Widgets"),
            L.T("Removes the news and weather board from the taskbar, along with the memory it uses in the background."),
            TweakEffect.SignOut, [Machine(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", RegValue.Dword(0), null)])
        { Presets = [Recommended] },
        new("start-recommendations-off", TweakCategory.Windows, L.T("Turn off recommendations in Start"),
            L.T("Start stops recommending apps from the Store and tips."),
            TweakEffect.Now, [Off(Advanced, "Start_IrisRecommendations")])
        { Presets = [Recommended] },
        new("setup-nags-off", TweakCategory.Windows, L.T("Stop the finish setting up screens"),
            L.T("Windows stops opening full screen pages after updates that push a Microsoft account, OneDrive and Microsoft 365."),
            TweakEffect.Now, [Off(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled")])
        { Presets = [Recommended] },

        // Services
        new("telemetry-service-off", TweakCategory.Services, L.T("Turn off the telemetry service"),
            L.T("Disables Connected User Experiences and Telemetry, the service that sends diagnostic data to Microsoft and runs in the background all the time."),
            TweakEffect.Restart, [Service("DiagTrack", 2), Service("dmwappushservice", 3)])
        { Presets = [Privacy] },
        new("maps-service-off", TweakCategory.Services, L.T("Turn off the maps download service"),
            L.T("Disables the service that keeps offline maps up to date. The Maps app still works online."),
            TweakEffect.Restart, [Service("MapsBroker", 2)])
        { Presets = [Recommended] },
        new("retail-demo-off", TweakCategory.Services, L.T("Turn off the store demo service"),
            L.T("Disables the service used only by PCs on display in shops."),
            TweakEffect.Restart, [Service("RetailDemo", 3)])
        { Presets = [Recommended] },
        new("sysmain-off", TweakCategory.Services, L.T("Turn off SysMain (Superfetch)"),
            L.T("Windows stops loading the apps you use most into memory ahead of time, which frees memory and disk activity. On a hard disk (HDD) apps start slower; on an SSD the difference is small."),
            TweakEffect.Restart, [Service("SysMain", 2)])
        { Careful = true },
        new("search-index-off", TweakCategory.Services, L.T("Turn off search indexing"),
            L.T("Windows stops reading your files in the background to search them faster. Searching in Start, File Explorer and Outlook becomes much slower."),
            TweakEffect.Restart, [Service("WSearch", 2)])
        { Careful = true },
        new("xbox-services-off", TweakCategory.Services, L.T("Turn off Xbox services"),
            L.T("Disables Xbox sign-in, cloud saves and networking. Games from the Xbox app and Game Pass stop working, and so does Xbox Live in other games."),
            TweakEffect.Restart, [Service("XblAuthManager", 3), Service("XblGameSave", 3), Service("XboxNetApiSvc", 3)])
        { Careful = true },
        new("print-spooler-off", TweakCategory.Services, L.T("Turn off printing"),
            L.T("Disables the Print Spooler. Nothing can be printed, not even to PDF, until it is turned back on."),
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
