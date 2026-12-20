namespace VocaLens.Services;

/// <summary>Colors, fonts and card styles of the app.</summary>
internal interface IVocaTheme
{
    /// <summary>Names of the color themes, in the order of their index.</summary>
    string[] Names { get; }

    /// <summary>Names of the interface fonts.</summary>
    string[] FontNames { get; }

    /// <summary>Names of the card color styles.</summary>
    string[] CardNames { get; }

    /// <summary>Index of the saved color theme.</summary>
    int Selection { get; }

    /// <summary>Index of the saved interface font.</summary>
    int FontSelection { get; }

    /// <summary>Index of the saved card color style.</summary>
    int CardSelection { get; }

    /// <summary>Applies the saved theme when the app starts.</summary>
    void Initialize(Application app);

    /// <summary>Applies and saves a theme.</summary>
    void Select(Application app, int index);

    /// <summary>Applies and saves the interface font.</summary>
    void SelectFont(Application app, int index);

    /// <summary>Applies and saves the card color style.</summary>
    void SelectCard(Application app, int index);
}

/// <summary>Colors, fonts and card styles of the app, saved in the app preferences.</summary>
internal sealed class VocaTheme : IVocaTheme
{
    private static readonly string[] ThemeNames = ["System", "Light", "Dark", "Midnight Amber", "Espresso Cashmere",
        "Navy Sage", "Nordic Rust", "Electric Cyan", "Neon Green"];
    private static readonly string[] InterfaceFontNames = ["System", "Open Sans", "Serif", "Condensed", "Monospace",
        "Vazirmatn", "Lora", "Atkinson Hyperlegible"];
    private static readonly string[] CardStyleNames = ["Match theme", "Lavender", "Mint", "Sand", "Ocean"];

    /// <inheritdoc/>
    public string[] Names => ThemeNames;

    /// <inheritdoc/>
    public string[] FontNames => InterfaceFontNames;

    /// <inheritdoc/>
    public string[] CardNames => CardStyleNames;
    private const string Preference = "app.palette.v2";
    // The theme list was replaced; the old setting is only used for System, Light and Dark.
    private const string OldPreference = "app.palette";
    private const string FontPreference = "app.font";
    private const string CardPreference = "app.card-color";
    /// <inheritdoc/>
    public int FontSelection => SavedFont;

    /// <inheritdoc/>
    public int CardSelection => SavedCardStyle;

    private static int SavedFont => Math.Clamp(Preferences.Default.Get(FontPreference, 0), 0, InterfaceFontNames.Length - 1);
    private static int SavedCardStyle => Math.Clamp(Preferences.Default.Get(CardPreference, 0), 0, CardStyleNames.Length - 1);

    /// <inheritdoc/>
    public void SelectFont(Application app, int index)
    {
        if (index < 0 || index >= InterfaceFontNames.Length) return;
        Preferences.Default.Set(FontPreference, index);
        Apply(app);
    }

    /// <inheritdoc/>
    public void SelectCard(Application app, int index)
    {
        if (index < 0 || index >= CardStyleNames.Length) return;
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
    // The six themes below use the exact colors of the chosen reference image.
    // Raised, Soft and Border are the surface color mixed a little with the text or primary color.
    // Midnight Slate & Amber: deep blue-black with warm gold.
    private static readonly Palette MidnightAmber = new("#0B0F19", "#1B2232", "#262D3C", "#F8FAFC", "#94A3B8",
        "#E58E26", "#D4AF37", "#444133", "#F8FAFC", "#4F4933");
    // Espresso & Cashmere: warm dark brown with cashmere gold.
    private static readonly Palette EspressoCashmere = new("#181210", "#2B1F1B", "#352925", "#F5F0EB", "#A89587",
        "#8E5A36", "#C29E74", "#4C3B2F", "#F5F0EB", "#554334");
    // Deep Navy & Sage: dark navy with muted sage green.
    private static readonly Palette NavySage = new("#0B1320", "#162235", "#212C3F", "#EDF2F4", "#7A8B9E",
        "#BFA280", "#5B846E", "#253842", "#EDF2F4", "#293D45");
    // Nordic Mineral & Rust: steel grey with terracotta.
    private static readonly Palette NordicRust = new("#141A22", "#232C37", "#2D3641", "#F1F5F9", "#8A9AA8",
        "#638596", "#C85A32", "#473636", "#F1F5F9", "#513936");
    // Electric Cyan: deep violet night with electric cyan.
    private static readonly Palette ElectricCyan = new("#0A081A", "#151133", "#1F1D3D", "#E2F9FF", "#505988",
        "#B026FF", "#00F0FF", "#104260", "#E2F9FF", "#0F4F6C");
    // Neon Green: near black with phosphor green.
    private static readonly Palette NeonGreen = new("#070912", "#131224", "#1E1E2E", "#EBFDF2", "#10B981",
        "#8B5CF6", "#39FF14", "#1B4620", "#EBFDF2", "#1E5420");

    /// <inheritdoc/>
    public int Selection => SavedTheme;

    private static int SavedTheme
    {
        get
        {
            int legacy = (AppTheme)Preferences.Default.Get("app.theme", (int)AppTheme.Unspecified) switch
            {
                AppTheme.Light => 1,
                AppTheme.Dark => 2,
                _ => 0
            };
            int oldTheme = Preferences.Default.Get(OldPreference, legacy);
            if (oldTheme > 2)
                oldTheme = 0;
            return Math.Clamp(Preferences.Default.Get(Preference, oldTheme), 0, ThemeNames.Length - 1);
        }
    }

    /// <inheritdoc/>
    public void Initialize(Application app)
    {
        app.RequestedThemeChanged += (_, _) => Apply(app);
        app.UserAppTheme = BaseTheme(SavedTheme);
        Apply(app);
    }

    /// <inheritdoc/>
    public void Select(Application app, int index)
    {
        if (index < 0 || index >= ThemeNames.Length) return;
        Preferences.Default.Set(Preference, index);
        AppTheme theme = BaseTheme(index);
        Preferences.Default.Set("app.theme", (int)theme);
        app.UserAppTheme = theme;
        Apply(app);
    }

    private static AppTheme BaseTheme(int index) => index switch
    {
        1 => AppTheme.Light,
        2 or 3 or 4 or 5 or 6 or 7 or 8 => AppTheme.Dark,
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

    /// <summary>
    /// Returns white or the dark canvas color, whichever is easier to read on <paramref name="background"/>.
    /// Light buttons (gold, cyan, green) get dark text, dark buttons get white text.
    /// </summary>
    private static Color TextColorOn(string background, string darkText)
    {
        Color button = Color.FromArgb(background);
        Color white = Colors.White;
        Color dark = Color.FromArgb(darkText);
        return Contrast(white, button) >= Contrast(dark, button) ? white : dark;
    }

    /// <summary>Luminance of a color, as used for the contrast ratio.</summary>
    private static double Luminance(Color color)
    {
        return 0.2126 * Linear(color.Red) + 0.7152 * Linear(color.Green) + 0.0722 * Linear(color.Blue);
    }

    private static double Linear(float channel)
    {
        if (channel <= 0.04045)
            return channel / 12.92;
        return Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    /// <summary>Contrast ratio between two colors (1 = same, 21 = black on white).</summary>
    private static double Contrast(Color left, Color right)
    {
        double a = Luminance(left);
        double b = Luminance(right);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static Color ReadableCardInk(string preferred, string fallback, string surface, string raised)
    {
        var ink = Color.FromArgb(preferred);
        return new[] { surface, raised }.All(background => Contrast(ink, Color.FromArgb(background)) >= 4.5)
            ? ink : Color.FromArgb(fallback);
    }

    private static Palette PaletteFor(int index, AppTheme system) => index switch
    {
        1 => Light, 2 => Dark, 3 => MidnightAmber, 4 => EspressoCashmere, 5 => NavySage, 6 => NordicRust,
        7 => ElectricCyan, 8 => NeonGreen,
        _ => system == AppTheme.Dark ? Dark : Light
    };

    private static void Apply(Application app)
    {
        var palette = PaletteFor(SavedTheme, app.PlatformAppTheme);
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
        resources["ThemeIconSurface"] = Color.FromArgb("#EFE7FF");
        resources["ThemeOnPrimary"] = TextColorOn(palette.Primary, palette.Canvas);
        // Soft glow of the primary color around the main panels, like in the reference image.
        // The plain System, Light and Dark themes have no glow.
        bool glow = palette != Light && palette != Dark;
        resources["ThemeGlow"] = new Shadow
        {
            Brush = new SolidColorBrush(Color.FromArgb(palette.Primary)),
            Offset = new Point(0, 0),
            Radius = 18,
            Opacity = glow ? 0.28f : 0f
        };
        resources["ThemeBorder"] = Color.FromArgb(palette.Border);
        resources["ThemeLine"] = new SolidColorBrush(Color.FromArgb(palette.Border));
        bool dark = palette != Light;
        (string card, string header, string line) = (SavedCardStyle, dark) switch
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
        resources["ThemeFont"] = SavedFont switch
        {
            1 => "OpenSansRegular",
            2 => OperatingSystem.IsAndroid() ? "serif" : "Georgia",
            3 => OperatingSystem.IsWindows() ? "Bahnschrift SemiCondensed" : OperatingSystem.IsAndroid() ? "sans-serif-condensed" : "AvenirNext-Regular",
            4 => OperatingSystem.IsWindows() ? "Consolas" : OperatingSystem.IsAndroid() ? "monospace" : "Menlo",
            5 => "Vazirmatn",
            6 => "Lora",
            7 => "Atkinson",
            _ => OperatingSystem.IsWindows() ? "Segoe UI" : OperatingSystem.IsAndroid() ? "sans-serif" : "Helvetica Neue"
        };
    }
}
