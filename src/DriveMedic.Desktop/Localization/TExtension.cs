using Avalonia.Markup.Xaml;
using DriveMedic.Core.Localization;

namespace DriveMedic.Desktop.Localization;

/// <summary>
/// XAML text in the current language: <c>Text="{l:T 'Free space'}"</c>. Resolved when the view loads;
/// switching language rebuilds the main window, so static text never goes stale.
/// Avoid apostrophes inside the quoted text (they end the XAML string).
/// </summary>
public sealed class TExtension(string text) : MarkupExtension
{
    public string Text { get; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Text);
}
