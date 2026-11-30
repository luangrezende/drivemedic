using DriveMedic.Core.Localization;

namespace DriveMedic.Desktop.ViewModels;

/// <summary>Language selector. Choosing a language saves it right away and asks the app to rebuild the window.</summary>
public sealed partial class MainViewModel
{
    public event Action? LanguageChanged;

    public IReadOnlyList<LanguageOption> Languages => L.Languages;

    public LanguageOption SelectedLanguage
    {
        get => L.Languages.First(l => l.Code == L.Current);
        set
        {
            if (value is null || value.Code == L.Current)
            {
                return;
            }
            Settings.Language = value.Code;
            TrySaveSettings();
            L.Use(value.Code);
            OnPropertyChanged();
            LanguageChanged?.Invoke();
        }
    }
}
