using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>Theme, font and card color of the settings page.</summary>
internal sealed class AppearanceSettingsViewModel : BaseViewModel
{
    /// <summary>Theme names in the app language.</summary>
    public string[] ThemeNames => VocaTheme.Names.Select(UiLanguage.Get).ToArray();

    /// <summary>Font names in the app language.</summary>
    public string[] FontNames => VocaTheme.FontNames.Select(UiLanguage.Get).ToArray();

    /// <summary>Card color names in the app language.</summary>
    public string[] CardColorNames => VocaTheme.CardNames.Select(UiLanguage.Get).ToArray();

    /// <summary>The chosen theme. Changing it applies the theme at once.</summary>
    public int ThemeIndex
    {
        get => VocaTheme.Selection;
        set
        {
            if (value < 0 || value == VocaTheme.Selection) return;
            VocaTheme.Select(Application.Current!, value);
            OnPropertyChanged(nameof(ThemeIndex));
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>The chosen font. Changing it applies the font at once.</summary>
    public int FontIndex
    {
        get => VocaTheme.FontSelection;
        set
        {
            if (value < 0 || value == VocaTheme.FontSelection) return;
            VocaTheme.SelectFont(Application.Current!, value);
            OnPropertyChanged(nameof(FontIndex));
        }
    }

    /// <summary>The chosen card color. Changing it applies the color at once.</summary>
    public int CardColorIndex
    {
        get => VocaTheme.CardSelection;
        set
        {
            if (value < 0 || value == VocaTheme.CardSelection) return;
            VocaTheme.SelectCard(Application.Current!, value);
            OnPropertyChanged(nameof(CardColorIndex));
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Short line in the settings menu, for example "Dark · Mint".</summary>
    public string Summary => $"{UiLanguage.Get(VocaTheme.Names[VocaTheme.Selection])} · {UiLanguage.Get(VocaTheme.CardNames[VocaTheme.CardSelection])}";

    /// <summary>Shows the names in the new app language.</summary>
    internal void Localize() => OnAllPropertiesChanged();
}
