using VocaLens.ViewModels;
using VocaLens.Services;

namespace VocaLens.Views;

public partial class SettingsView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly string[] targets = ["fa", "en", "de", "fr", "it", "es", "ar", "uk", "tr"];
    private bool ready;

    internal SettingsView(ScannerViewModel model) // Opens provider preferences
    {
        this.model = model;
        InitializeComponent();
        PageHeader.Attach(this);
        BindingContext = model;
        InterfaceLanguage.ItemsSource = new[] { "English", "Deutsch", "فارسی", "Українська", "Türkçe" };
        InterfaceLanguage.SelectedIndex = Array.IndexOf(UiLanguage.Codes, UiLanguage.Current);
        SetThemes();
        Target.ItemsSource = new[] { "فارسی", "English", "Deutsch", "Français", "Italiano", "Español", "العربية", "Українська", "Türkçe" };
        Target.SelectedIndex = Array.IndexOf(targets, Preferences.Default.Get("translation.language", "fa"));
        Scan.ItemsSource = ScanLanguages.All.Select(x => x.Name).ToArray();
        Scan.SelectedIndex = Array.IndexOf(ScanLanguages.All, ScanLanguages.Current);
        ready = true;
        UpdateScanChoice();
    }

    private void SetThemes() // Shows the saved appearance
    {
        Theme.ItemsSource = new[] { UiLanguage.Get("System"), UiLanguage.Get("Light"), UiLanguage.Get("Dark") };
        Theme.SelectedIndex = Application.Current!.UserAppTheme switch { AppTheme.Light => 1, AppTheme.Dark => 2, _ => 0 };
    }

    private void ChangeTheme(object? sender, EventArgs e) // Applies theme immediately
    {
        if (!ready || Theme.SelectedIndex < 0) return;
        var value = Theme.SelectedIndex switch { 1 => AppTheme.Light, 2 => AppTheme.Dark, _ => AppTheme.Unspecified };
        Application.Current!.UserAppTheme = value;
        Preferences.Default.Set("app.theme", (int)value);
    }

    private void ChangeInterface(object? sender, EventArgs e) // Changes the interface language
    {
        if (!ready || InterfaceLanguage.SelectedIndex < 0) return;
        Preferences.Default.Set("app.language", UiLanguage.Codes[InterfaceLanguage.SelectedIndex]);
        UiLanguage.Apply(Application.Current!);
        ready = false;
        SetThemes();
        ready = true;
        UpdateScanChoice();
    }

    private void ChangeTarget(object? sender, EventArgs e) // Saves the translation language
    {
        if (ready && Target.SelectedIndex >= 0) Preferences.Default.Set("translation.language", targets[Target.SelectedIndex]);
    }

    private void ScanChoiceChanged(object? sender, EventArgs e) => UpdateScanChoice(); // Describes the selected pack

    private void UpdateScanChoice() // Distinguishes downloads from installed models
    {
        if (!ready || Scan.SelectedIndex < 0) return;
        var language = ScanLanguages.All[Scan.SelectedIndex];
        bool installed = ScanLanguages.Available(language);
        Install.Text = UiLanguage.Get(installed ? "Use scan language" : "Download and use");
        LanguageStatus.Text = installed ? UiLanguage.Get("Ready offline") : "";
    }

    private async void InstallLanguage(object? sender, EventArgs e) // Activates an offline scan language
    {
        if (Scan.SelectedIndex < 0) return;
        var language = ScanLanguages.All[Scan.SelectedIndex];
        Scan.IsEnabled = Install.IsEnabled = false;
        LanguageStatus.Text = UiLanguage.Get("Preparing language…");
        try
        {
            await ScanLanguages.PrepareAsync(language, true);
            Preferences.Default.Set("scan.language", language.Code);
            UpdateScanChoice();
            LanguageStatus.Text = $"{language.Name} · {UiLanguage.Get("Ready offline")}";
        }
        catch (Exception) { LanguageStatus.Text = UiLanguage.Get("Language download failed. Try again."); }
        finally { Scan.IsEnabled = Install.IsEnabled = true; }
    }

    private void ProviderChanged(object? sender, EventArgs e) // Clears key entry on provider change
    {
        if (!ready) return;
        Key.Text = KeyStatus.Text = string.Empty;
    }

    private async void SaveKey(object? sender, EventArgs e) // Stores a provider credential
    {
        if (string.IsNullOrWhiteSpace(Key.Text)) return;
        var provider = model.SelectedProvider;
        try
        {
            await SecureStorage.Default.SetAsync("provider.key." + provider, Key.Text.Trim());
            Key.Text = string.Empty;
            KeyStatus.Text = $"{provider} · {UiLanguage.Get("Key saved")}";
        }
        catch (Exception) { KeyStatus.Text = UiLanguage.Get("Secure storage unavailable"); }
    }

    private void ForgetKey(object? sender, EventArgs e) // Removes the stored credential
    {
        try
        {
            SecureStorage.Default.Remove("provider.key." + model.SelectedProvider);
            Key.Text = string.Empty;
            KeyStatus.Text = UiLanguage.Get("Saved key removed");
        }
        catch (Exception) { KeyStatus.Text = UiLanguage.Get("Secure storage unavailable"); }
    }
}
