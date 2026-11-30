using System.IO.Enumeration;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Apps;

/// <summary>A Store app that Windows or the PC maker installs and many people never use. <paramref name="Patterns"/>
/// are package names, with <c>*</c> for any text. <paramref name="Suggested"/> apps are checked for removal by default;
/// the others are used by some people and only listed.</summary>
public sealed record BloatApp(string Id, string[] Patterns, string Name, string? Note, bool Suggested)
{
    public bool Matches(string packageName) =>
        Patterns.Any(p => FileSystemName.MatchesSimpleExpression(p, packageName, ignoreCase: true));
}

/// <summary>The apps the Remove apps page offers. It is an allow list: anything not named here (the Store, App
/// Installer, Photos, Calculator, Notepad, Terminal, Windows Security, frameworks) is never shown or removed.</summary>
public static class AppCatalog
{
    public static IReadOnlyList<BloatApp> All() =>
    [
        // Usually unwanted
        new("news", ["Microsoft.BingNews"], L.T("News"), null, true),
        new("weather", ["Microsoft.BingWeather"], L.T("Weather"), null, true),
        new("money-sports", ["Microsoft.BingFinance", "Microsoft.BingSports"], L.T("Money and Sports"), null, true),
        new("tips", ["Microsoft.Getstarted"], L.T("Tips"), null, true),
        new("get-help", ["Microsoft.GetHelp"], L.T("Get Help"), null, true),
        new("feedback-hub", ["Microsoft.WindowsFeedbackHub"], L.T("Feedback Hub"), null, true),
        new("office-hub", ["Microsoft.MicrosoftOfficeHub"], L.T("Microsoft 365 (Office)"),
            L.T("The app that advertises Microsoft 365. Word, Excel and the other Office apps you installed stay."), true),
        new("solitaire", ["Microsoft.MicrosoftSolitaireCollection"], L.T("Solitaire and Casual Games"), L.T("Free with ads."), true),
        new("clipchamp", ["Clipchamp.Clipchamp"], L.T("Clipchamp"), L.T("Video editor."), true),
        new("maps", ["Microsoft.WindowsMaps"], L.T("Maps"), null, true),
        new("movies", ["Microsoft.ZuneVideo"], L.T("Movies and TV"), null, true),
        new("people", ["Microsoft.People"], L.T("People"), null, true),
        new("mail-calendar", ["microsoft.windowscommunicationsapps"], L.T("Mail and Calendar"),
            L.T("Replaced by the new Outlook; Microsoft no longer supports it."), true),
        new("skype", ["Microsoft.SkypeApp"], L.T("Skype"), L.T("Discontinued by Microsoft."), true),
        new("cortana", ["Microsoft.549981C3F5F10"], L.T("Cortana"), L.T("Discontinued by Microsoft."), true),
        new("dev-home", ["Microsoft.Windows.DevHome"], L.T("Dev Home"), L.T("Discontinued by Microsoft."), true),
        new("power-automate", ["Microsoft.PowerAutomateDesktop"], L.T("Power Automate"), null, true),
        new("mobile-plans", ["Microsoft.OneConnect"], L.T("Mobile Plans"), null, true),
        new("mixed-reality", ["Microsoft.MixedReality.Portal"], L.T("Mixed Reality Portal"), null, true),
        new("3d-apps", ["Microsoft.Microsoft3DViewer", "Microsoft.3DBuilder", "Microsoft.Print3D", "Microsoft.MSPaint"], L.T("3D Viewer and Paint 3D"),
            L.T("The classic Paint stays."), true),
        new("copilot", ["Microsoft.Copilot", "Microsoft.Windows.Ai.Copilot.Provider"], L.T("Copilot"),
            L.T("The AI assistant app. Copilot in Edge and on the web keep working."), true),
        new("games-promo", ["king.com.*", "*.CandyCrush*"], L.T("Candy Crush and other King games"), L.T("Installed as a promotion."), true),
        new("social-promo", ["Facebook.*", "*.Instagram*", "*TikTok*", "*.LinkedInforWindows"], L.T("Facebook, Instagram, TikTok and LinkedIn"),
            L.T("Installed as a promotion."), true),
        new("video-promo", ["Disney.*", "AmazonVideo.PrimeVideo"], L.T("Disney+ and Prime Video"), L.T("Installed as a promotion."), true),

        // Used by some people
        new("xbox", ["Microsoft.GamingApp", "Microsoft.XboxApp"], L.T("Xbox"), L.T("Needed for Game Pass and games bought in the Xbox app."), false),
        new("game-bar", ["Microsoft.XboxGamingOverlay"], L.T("Game Bar"), L.T("Game recording, screenshots with Win+Alt+PrtScn and the FPS counter stop working."), false),
        new("phone-link", ["Microsoft.YourPhone"], L.T("Phone Link"), L.T("Texts, calls and photos from your phone on the PC."), false),
        new("teams", ["MSTeams", "MicrosoftTeams"], L.T("Microsoft Teams"), L.T("Remove it only if you do not use Teams for work or school."), false),
        new("outlook", ["Microsoft.OutlookForWindows"], L.T("Outlook (new)"), L.T("The mail app that comes with Windows 11."), false),
        new("todo", ["Microsoft.Todos"], L.T("Microsoft To Do"), null, false),
        new("family", ["MicrosoftCorporationII.MicrosoftFamily"], L.T("Microsoft Family Safety"), L.T("Parental controls."), false),
        new("quick-assist", ["MicrosoftCorporationII.QuickAssist"], L.T("Quick Assist"),
            L.T("Lets someone control the PC remotely to help. Scammers ask people to open it, so removing it is safer if nobody helps you this way."), false),
        new("media-player", ["Microsoft.ZuneMusic"], L.T("Media Player"), L.T("Plays music and videos."), false),
        new("sound-recorder", ["Microsoft.WindowsSoundRecorder"], L.T("Sound Recorder"), null, false),
        new("clock", ["Microsoft.WindowsAlarms"], L.T("Clock"), L.T("Alarms, timers and focus sessions."), false),
        new("sticky-notes", ["Microsoft.MicrosoftStickyNotes"], L.T("Sticky Notes"), null, false),
        new("spotify", ["SpotifyAB.SpotifyMusic"], L.T("Spotify"), null, false),
        new("netflix", ["*.Netflix"], L.T("Netflix"), null, false),
    ];

    /// <summary>The catalog entry for a package, if any.</summary>
    public static BloatApp? Find(IEnumerable<BloatApp> catalog, string packageName) => catalog.FirstOrDefault(a => a.Matches(packageName));
}
