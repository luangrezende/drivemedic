using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Tweaks;

/// <summary>The tweaks the app offers. Only documented Windows settings that can be undone; nothing that trades
/// security, stability or updates for a benchmark number (no timer, boot, memory, driver or mitigation hacks).</summary>
public static class TweakCatalog
{
    public const string Recommended = "recommended";
    public const string Gaming = "gaming";
    public const string Privacy = "privacy";

    public static readonly string[] PresetIds = [Recommended, Gaming, Privacy];

    private const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

    private static RegSetting User(string key, string name, RegValue target, RegValue? standard) => new(RegHive.CurrentUser, key, name, target, standard);

    private static RegSetting Machine(string key, string name, RegValue target, RegValue? standard) => new(RegHive.LocalMachine, key, name, target, standard);

    private static RegSetting Off(string key, string name) => User(key, name, RegValue.Dword(0), RegValue.Dword(1));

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
        { PowerPlan = true, AvoidOnBattery = true, Presets = [Gaming] },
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
    ];

    public static string CategoryTitle(TweakCategory category) => category switch
    {
        TweakCategory.Games => L.T("Games"),
        TweakCategory.Responsiveness => L.T("Speed and responsiveness"),
        TweakCategory.Privacy => L.T("Privacy"),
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
