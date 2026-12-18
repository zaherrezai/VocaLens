using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>Theme, font and card color of the settings page.</summary>
internal sealed class AppearanceSettingsViewModel : BaseViewModel
{
    private readonly IVocaTheme theme;

    internal AppearanceSettingsViewModel(IVocaTheme theme)
    {
        this.theme = theme;
    }

    /// <summary>Theme names in the app language.</summary>
    public string[] ThemeNames => theme.Names.Select(UiLanguage.Get).ToArray();

    /// <summary>Font names in the app language.</summary>
    public string[] FontNames => theme.FontNames.Select(UiLanguage.Get).ToArray();

    /// <summary>Card color names in the app language.</summary>
    public string[] CardColorNames => theme.CardNames.Select(UiLanguage.Get).ToArray();

    /// <summary>The chosen theme. Changing it applies the theme at once.</summary>
    public int ThemeIndex
    {
        get => theme.Selection;
        set
        {
            if (value < 0 || value == theme.Selection) return;
            theme.Select(Application.Current!, value);
            OnPropertyChanged(nameof(ThemeIndex));
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>The chosen font. Changing it applies the font at once.</summary>
    public int FontIndex
    {
        get => theme.FontSelection;
        set
        {
            if (value < 0 || value == theme.FontSelection) return;
            theme.SelectFont(Application.Current!, value);
            OnPropertyChanged(nameof(FontIndex));
        }
    }

    /// <summary>The chosen card color. Changing it applies the color at once.</summary>
    public int CardColorIndex
    {
        get => theme.CardSelection;
        set
        {
            if (value < 0 || value == theme.CardSelection) return;
            theme.SelectCard(Application.Current!, value);
            OnPropertyChanged(nameof(CardColorIndex));
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Short line in the settings menu, for example "Dark · Mint".</summary>
    public string Summary => $"{UiLanguage.Get(theme.Names[theme.Selection])} · {UiLanguage.Get(theme.CardNames[theme.CardSelection])}";

    /// <summary>Shows the names in the new app language.</summary>
    internal void Localize() => OnAllPropertiesChanged();
}
