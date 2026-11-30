using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Overtune.Core;
using Overtune.Core.Localization;
using Overtune.Core.Updates;
using Overtune.Desktop.ViewModels;
using Overtune.Desktop.Views;

namespace Overtune.Desktop;

public partial class App : Avalonia.Application
{
    public override void Initialize()
    {
        // Text language and number/date format come from the saved choice (or the Windows display language).
        L.Use(Settings.Load(AppPaths.Default).Language);
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Directory.CreateDirectory(AppPaths.Default.Root);
            desktop.MainWindow = CreateWindow(desktop, openSettings: false);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private MainWindow CreateWindow(IClassicDesktopStyleApplicationLifetime desktop, bool openSettings)
    {
        var vm = new MainViewModel(AppPaths.Default, KnownFolders.Real, releaseNotes: new ReleaseNotesSource(new HttpClient()));
        if (openSettings)
        {
            vm.SelectedNav = vm.NavSettings;
        }
        var window = new MainWindow { Icon = AppIcon.Create(), DataContext = vm };
        vm.LanguageChanged += () => Dispatcher.UIThread.Post(() => Rebuild(desktop, window));
        return window;
    }

    /// <summary>XAML text is resolved when a view loads, so a new language means a new window in the same place.</summary>
    private void Rebuild(IClassicDesktopStyleApplicationLifetime desktop, MainWindow old)
    {
        var fresh = CreateWindow(desktop, openSettings: true);
        fresh.WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.Manual;
        fresh.Position = old.Position;
        fresh.Width = old.Width;
        fresh.Height = old.Height;
        fresh.WindowState = old.WindowState;
        desktop.MainWindow = fresh;
        fresh.Show();
        old.Close();
    }
}
