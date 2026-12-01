using VocaLens.ViewModels;
using VocaLens.Services;
using VocaLens.Services.Packages;
using VocaLens.Services.Dictionaries;
using VocaLens.Models;

namespace VocaLens.Views;

public partial class SettingsView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly string[] targets = ["fa", "en", "de", "fr", "it", "es", "ar", "uk", "tr"];
    private bool ready;
    private bool managingPackage;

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
        UpdateDictionaryChoice();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshPackagesAsync();
    }

    private async Task RefreshPackagesAsync()
    {
        PackageHeading.Text = UiLanguage.Get("Downloaded packages");
        PackageList.Clear();
        foreach (var language in LanguageRegistry.Default.All)
        foreach (var package in language.Packages.Where(item => !item.Bundled && item.Url != null))
        {
#if ANDROID
            if (package.Type == ResourcePackageType.Ocr) continue;
#endif
            var state = await ResourcePackageManager.Default.GetStateAsync(package);
            if (state.Status == PackageStatus.NotInstalled) continue;
            var remove = new Button { Text = UiLanguage.Get("Remove"), IsEnabled = !managingPackage };
            remove.Clicked += async (_, _) => await RemovePackageAsync(package, language.Name);
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new Label { Text = $"{language.Name} · {package.FileName} · {FormatBytes(state.Bytes)}",
                VerticalOptions = LayoutOptions.Center });
            row.Add(remove, 1);
            PackageList.Add(row);
        }
        PackageHeading.IsVisible = PackageList.Count > 0;
    }

    private async Task RemovePackageAsync(ResourcePackageDefinition package, string languageName)
    {
        if (managingPackage) return;
        managingPackage = true;
        try
        {
            if (!await DisplayAlertAsync(languageName, UiLanguage.Get("Remove this downloaded package?"),
                UiLanguage.Get("Remove"), UiLanguage.Get("Cancel"))) return;
            if (package.Type == ResourcePackageType.Dictionary)
                await new DictionaryPackageInstaller().RemoveAsync(package);
            else
                await ResourcePackageManager.Default.RemoveAsync(package);
            if (package.Type == ResourcePackageType.Ocr && ScanLanguages.Current.Code == package.SourceLanguage)
                Preferences.Default.Set("scan.language", "de");
            UpdateScanChoice();
        }
        catch (IOException)
        {
            await DisplayAlertAsync(languageName, UiLanguage.Get("Could not remove the package."), "OK");
        }
        finally
        {
            managingPackage = false;
            UpdateDictionaryChoice();
            await RefreshPackagesAsync();
        }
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
        UpdateDictionaryChoice();
    }

    private async void ChangeTarget(object? sender, EventArgs e)
    {
        if (!ready || Target.SelectedIndex < 0 || managingPackage) return;
        string target = targets[Target.SelectedIndex];
        Preferences.Default.Set("translation.language", target);
        UpdateDictionaryChoice();
        await PrepareSelectedDictionaryAsync();
    }

    private ResourcePackageDefinition? SelectedDictionary() =>
        Target.SelectedIndex < 0 ? null : LanguageRegistry.Default.Find(ScanLanguages.Current.Code)?.Packages.FirstOrDefault(
            item => item.Type == ResourcePackageType.Dictionary && item.TargetLanguage == targets[Target.SelectedIndex] && !item.Bundled);

    private void UpdateDictionaryChoice()
    {
        InstallDictionary.Text = UiLanguage.Get("Download dictionary");
        var package = SelectedDictionary();
        InstallDictionary.IsVisible = package != null &&
            ResourcePackageManager.Default.GetStateAsync(package).GetAwaiter().GetResult().Status != PackageStatus.Installed;
    }

    private async void InstallSelectedDictionary(object? sender, EventArgs e) => await PrepareSelectedDictionaryAsync();

    private async Task PrepareSelectedDictionaryAsync()
    {
        if (managingPackage) return;
        var dictionary = SelectedDictionary();
        if (dictionary == null) return;
        managingPackage = true;
        Target.IsEnabled = Scan.IsEnabled = Install.IsEnabled = PackageList.IsEnabled = InstallDictionary.IsEnabled = false;
        try
        {
            string label = $"{dictionary.SourceLanguage} → {dictionary.TargetLanguage}";
            var state = await ResourcePackageManager.Default.GetStateAsync(dictionary, verifyHash: true);
            if (state.Status != PackageStatus.Installed && !await DisplayAlertAsync(label,
                $"{UiLanguage.Get("Download dictionary?")} {FormatBytes(dictionary.SizeBytes ?? 0)}",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            LanguageStatus.Text = UiLanguage.Get("Preparing language…");
            LanguageProgress.Progress = 0;
            LanguageProgress.IsVisible = state.Status != PackageStatus.Installed;
            var progress = new Progress<PackageProgress>(value =>
            {
                if (!LanguageProgress.IsVisible) return;
                LanguageProgress.Progress = (value.Percentage ?? 0) / 100;
                LanguageStatus.Text = $"{label} · {FormatBytes(value.BytesReceived)} · {value.Percentage:0}%";
            });
            await new DictionaryPackageInstaller().EnsureInstalledAsync(dictionary, progress);
            LanguageStatus.Text = $"{label} · {UiLanguage.Get("Ready offline")}";
        }
        catch (Exception)
        {
            LanguageStatus.Text = UiLanguage.Get("Language download failed. Try again.");
        }
        finally
        {
            managingPackage = false;
            Target.IsEnabled = Scan.IsEnabled = Install.IsEnabled = PackageList.IsEnabled = InstallDictionary.IsEnabled = true;
            LanguageProgress.IsVisible = false;
            UpdateDictionaryChoice();
            await RefreshPackagesAsync();
        }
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
        LanguageProgress.Progress = 0;
        LanguageProgress.IsVisible = !ScanLanguages.Available(language);
        LanguageStatus.Text = UiLanguage.Get("Preparing language…");
        try
        {
            var progress = new Progress<PackageProgress>(value =>
            {
                if (value.Percentage is double percent)
                {
                    LanguageProgress.Progress = percent / 100d;
                    LanguageStatus.Text = $"{FormatBytes(value.BytesReceived)} / {FormatBytes(value.TotalBytes!.Value)} · {percent:0}%";
                }
                else LanguageStatus.Text = FormatBytes(value.BytesReceived);
            });
            await ScanLanguages.PrepareAsync(language, true, progress);
            Preferences.Default.Set("scan.language", language.Code);
            UpdateScanChoice();
            UpdateDictionaryChoice();
            LanguageStatus.Text = $"{language.Name} · {UiLanguage.Get("Ready offline")}";
        }
        catch (Exception) { LanguageStatus.Text = UiLanguage.Get("Language download failed. Try again."); }
        finally
        {
            Scan.IsEnabled = Install.IsEnabled = true;
            LanguageProgress.IsVisible = false;
            await RefreshPackagesAsync();
        }
    }

    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:0.0} MB"
        : $"{Math.Max(1, bytes / 1024d):0.0} KB";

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
