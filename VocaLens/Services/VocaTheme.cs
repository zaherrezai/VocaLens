namespace VocaLens.Services;

/// <summary>Colors, fonts and card styles of the app.</summary>
internal static class VocaTheme
{
    internal static readonly string[] Names = ["System", "Light", "Dark", "Paper", "Midnight", "Sage", "Dusk", "Slate", "Lavender"];
    internal static readonly string[] FontNames = ["System", "Open Sans", "Serif", "Condensed", "Monospace"];
    internal static readonly string[] CardNames = ["Match theme", "Lavender", "Mint", "Sand", "Ocean"];
    private const string Preference = "app.palette";
    private const string FontPreference = "app.font";
    private const string CardPreference = "app.card-color";
    internal static int FontSelection => Math.Clamp(Preferences.Default.Get(FontPreference, 0), 0, FontNames.Length - 1);
    internal static int CardSelection => Math.Clamp(Preferences.Default.Get(CardPreference, 0), 0, CardNames.Length - 1);

    /// <summary>Applies and saves the interface font.</summary>
    internal static void SelectFont(Application app, int index)
    {
        if (index < 0 || index >= FontNames.Length) return;
        Preferences.Default.Set(FontPreference, index);
        Apply(app);
    }

    /// <summary>Applies and saves the card color style.</summary>
    internal static void SelectCard(Application app, int index)
    {
        if (index < 0 || index >= CardNames.Length) return;
        Preferences.Default.Set(CardPreference, index);
        Apply(app);
    }

    /// <summary>One color set of a theme.</summary>
    private sealed record Palette(string Canvas, string Surface, string Raised, string Text, string Muted,
        string Accent, string Primary, string Soft, string OnSoft, string Border);

    private static readonly Palette Light = new("#F1F4F7", "#F8FBFD", "#E7EFF7", "#202B3A", "#506274",
        "#1763AA", "#1763AA", "#DCEBFA", "#174B78", "#C9D9E7");
    private static readonly Palette Dark = new("#141B24", "#202A36", "#293747", "#F4F8FC", "#C1CFDD",
        "#9AC8F4", "#285E91", "#274764", "#EAF5FF", "#42566B");
    private static readonly Palette Paper = new("#F7F1E5", "#FFFAF1", "#F1E7D6", "#30251D", "#695646",
        "#774324", "#864C2B", "#F4DFCA", "#512E1B", "#DAC5AA");
    private static readonly Palette Midnight = new("#10131E", "#181D2B", "#252C40", "#F1F4FF", "#BDCAE5",
        "#BBCDFF", "#394D92", "#303A5E", "#EDF2FF", "#495572");

    private static readonly Palette Sage = new("#EEF3EE", "#F8FBF7", "#E1EDE3", "#1D3127", "#486152",
        "#2F6E50", "#346750", "#D5E9DA", "#204D36", "#C4D8C8");
    private static readonly Palette Dusk = new("#241A27", "#302234", "#443148", "#FDF2FA", "#DFC5DC",
        "#F2ADD5", "#853A70", "#583553", "#FDE7F6", "#6F536C");
    private static readonly Palette Slate = new("#EAF0F5", "#F6F9FC", "#E0EAF2", "#182F42", "#4D6475",
        "#285F84", "#2B5B78", "#D8E9F5", "#183F5A", "#C2D3E1");

    private static readonly Palette Lavender = new("#F5F1FC", "#FDFBFF", "#EFE8FA", "#30223E", "#635271",
        "#6742A5", "#6742A5", "#EADDFA", "#4B3276", "#D8C8EB");

    internal static int Selection
    {
        get
        {
            int legacy = (AppTheme)Preferences.Default.Get("app.theme", (int)AppTheme.Unspecified) switch
            {
                AppTheme.Light => 1,
                AppTheme.Dark => 2,
                _ => 0
            };
            return Math.Clamp(Preferences.Default.Get(Preference, legacy), 0, Names.Length - 1);
        }
    }

    /// <summary>Applies the saved theme when the app starts.</summary>
    internal static void Initialize(Application app)
    {
        app.RequestedThemeChanged += (_, _) => Apply(app);
        app.UserAppTheme = BaseTheme(Selection);
        Apply(app);
    }

    /// <summary>Applies and saves a theme.</summary>
    internal static void Select(Application app, int index)
    {
        if (index < 0 || index >= Names.Length) return;
        Preferences.Default.Set(Preference, index);
        AppTheme theme = BaseTheme(index);
        Preferences.Default.Set("app.theme", (int)theme);
        app.UserAppTheme = theme;
        Apply(app);
    }

    private static AppTheme BaseTheme(int index) => index switch
    {
        1 or 3 or 5 or 7 or 8 => AppTheme.Light,
        2 or 4 or 6 => AppTheme.Dark,
        _ => AppTheme.Unspecified
    };

    private static void ApplyCommandIcons(ResourceDictionary resources, bool dark)
    {
        foreach (string name in new[] { "add", "addselection", "addword", "back", "basket", "camera", "cards", "copy", "delete", "edit", "export", "import", "folder", "globe", "heart", "image", "language", "paste", "phrase", "practice", "select", "selectall", "settings", "star", "text", "unselect", "volume", "word", "home", "progress", "cut", "sort", "organize", "close", "refresh", "send", "chevron" })
        {
            resources[$"V9Icon_{name}"] = ImageSource.FromFile($"v9_{name}_{(dark ? "dark" : "normal")}.png");
            if (name is "home" or "cards" or "progress" or "settings" or "heart" or "star" or "word" or "phrase" or "select" or "selectall" or "unselect" or "addselection")
                resources[$"V9Icon_{name}_active"] = ImageSource.FromFile($"v9_{name}_{(dark ? "dark_active" : "active")}.png");
        }
    }

    private static Color ReadableCardInk(string preferred, string fallback, string surface, string raised)
    {
        static double Luminance(Color color)
        {
            static double Linear(float channel) => channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(color.Red) + 0.7152 * Linear(color.Green) + 0.0722 * Linear(color.Blue);
        }

        static double Contrast(Color left, Color right)
        {
            double a = Luminance(left), b = Luminance(right);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        var ink = Color.FromArgb(preferred);
        return new[] { surface, raised }.All(background => Contrast(ink, Color.FromArgb(background)) >= 4.5)
            ? ink : Color.FromArgb(fallback);
    }

    private static Palette PaletteFor(int index, AppTheme system) => index switch
    {
        1 => Light, 2 => Dark, 3 => Paper, 4 => Midnight, 5 => Sage, 6 => Dusk, 7 => Slate, 8 => Lavender,
        _ => system == AppTheme.Dark ? Dark : Light
    };

    private static void Apply(Application app)
    {
        var palette = PaletteFor(Selection, app.PlatformAppTheme);
        var resources = app.Resources;
        resources["ThemeCanvas"] = Color.FromArgb(palette.Canvas);
        resources["ThemeSurface"] = Color.FromArgb(palette.Surface);
        resources["ThemeRaised"] = Color.FromArgb(palette.Raised);
        resources["ThemeText"] = Color.FromArgb(palette.Text);
        resources["ThemeMuted"] = Color.FromArgb(palette.Muted);
        resources["ThemeAccent"] = Color.FromArgb(palette.Accent);
        resources["ThemePrimary"] = Color.FromArgb(palette.Primary);
        resources["ThemeSoft"] = Color.FromArgb(palette.Soft);
        resources["ThemeOnSoft"] = Color.FromArgb(palette.OnSoft);
        resources["ThemeIconSurface"] = Color.FromArgb(Selection switch
        {
            3 => "#F4DFCA", 4 => "#DFE7FF", _ => "#EFE7FF"
        });
        resources["ThemeBorder"] = Color.FromArgb(palette.Border);
        resources["ThemeLine"] = new SolidColorBrush(Color.FromArgb(palette.Border));
        bool dark = palette == Dark || palette == Midnight || palette == Dusk;
        (string card, string header, string line) = (CardSelection, dark) switch
        {
            (1, false) => ("#F3EAFF", "#E6D8F8", "#B59AD6"),
            (1, true) => ("#30233F", "#3A2D4D", "#79629A"),
            (2, false) => ("#E7F5EF", "#D5EBE1", "#83B7A1"),
            (2, true) => ("#182F2B", "#213C36", "#4D8272"),
            (3, false) => ("#F9EFDA", "#F0DFC0", "#C6A46B"),
            (3, true) => ("#34291C", "#453723", "#896D42"),
            (4, false) => ("#E7F1FF", "#D7E7FC", "#8DAAD1"),
            (4, true) => ("#192C44", "#243954", "#557BA6"),
            _ => (palette.Surface, palette.Raised, palette.Border)
        };
        ApplyCommandIcons(resources, dark);
        resources["ThemeScanSelected"] = Color.FromArgb(palette.Primary).WithAlpha(.47f);
        resources["ThemeScanAdded"] = Color.FromArgb(palette.Muted).WithAlpha(.25f);
        resources["ThemeScanOutline"] = Color.FromArgb(palette.Muted).WithAlpha(.65f);
        resources["ThemeNavigationHover"] = Color.FromArgb(palette.Accent).WithAlpha(.08f);
        resources["ThemeNavigationPressed"] = Color.FromArgb(palette.Accent).WithAlpha(.13f);
        resources["ThemeCard"] = Color.FromArgb(card);
        resources["ThemeCardRaised"] = Color.FromArgb(header);
        resources["ThemeCardLine"] = new SolidColorBrush(Color.FromArgb(line));
        resources["ThemeCardAccent"] = ReadableCardInk(palette.Accent, palette.Text, card, header);
        resources["ThemeCardMuted"] = ReadableCardInk(palette.Muted, palette.Text, card, header);
        resources["ThemeDisplayFont"] = UiLanguage.Current is "fa" or "ar" or "zh" or "uk"
            ? OperatingSystem.IsWindows() ? "Segoe UI" : OperatingSystem.IsAndroid() ? "serif" : "Helvetica Neue"
            : "VocaDisplay";
        resources["ThemeCommandSurface"] = Color.FromArgb(palette.Surface);
        resources["ThemeFont"] = FontSelection switch
        {
            1 => "OpenSansRegular",
            2 => OperatingSystem.IsAndroid() ? "serif" : "Georgia",
            3 => OperatingSystem.IsWindows() ? "Bahnschrift SemiCondensed" : OperatingSystem.IsAndroid() ? "sans-serif-condensed" : "AvenirNext-Regular",
            4 => OperatingSystem.IsWindows() ? "Consolas" : OperatingSystem.IsAndroid() ? "monospace" : "Menlo",
            _ => OperatingSystem.IsWindows() ? "Segoe UI" : OperatingSystem.IsAndroid() ? "sans-serif" : "Helvetica Neue"
        };
    }
}
