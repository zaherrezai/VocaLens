using VocaLens.ViewModels;
using VocaLens.Services;
using VocaLens.Services.Packages;
using VocaLens.Services.Dictionaries;
using VocaLens.Models;
using VocaLens.Services.Translation;

namespace VocaLens.Views;

public partial class SettingsView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly LanguageDefinition[] sourceLanguages = LanguageRegistry.Default.All
        .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationSource)).ToArray();
    private readonly LanguageDefinition[] targetLanguages = LanguageRegistry.Default.All
        .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
    private bool ready;
    private bool managingPackage;

    internal SettingsView(ScannerViewModel model) // Opens provider preferences
    {
        this.model = model;
        InitializeComponent();
        CheckUpdates.IsVisible = AppUpdates.Supported;
        PageHeader.Attach(this, model);
        BindingContext = model;
        InterfaceLanguage.ItemsSource = new[] { "English", "Deutsch", "فارسی", "Українська", "Türkçe" };
        InterfaceLanguage.SelectedIndex = Array.IndexOf(UiLanguage.Codes, UiLanguage.Current);
        SetThemes();
        var pair = TranslationLanguages.Current;
        Source.ItemsSource = sourceLanguages.Select(language => language.Name).ToArray();
        Target.ItemsSource = targetLanguages.Select(language => language.Name).ToArray();
        Source.SelectedIndex = Array.FindIndex(sourceLanguages, language => language.Code == pair.SourceLanguage);
        Target.SelectedIndex = Array.FindIndex(targetLanguages, language => language.Code == pair.TargetLanguage);
        ready = true;
        UpdateScanChoice();
        UpdateDictionaryChoice();
        InitializeOfflineTranslation();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshPackagesAsync();
        await RefreshOfflineAsync();
    }

    private async void ToggleSection(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: View section }) return;
        section.IsVisible = !section.IsVisible;
        UpdateSectionTitles();
        if (OperatingSystem.IsWindows() && section == OfflineControls && section.IsVisible)
            await RefreshOfflineAsync();
    }

    private void UpdateSectionTitles()
    {
        OfflineHeading.Text = SectionTitle(OfflineControls, "Offline models");
        OcrHeading.Text = SectionTitle(OcrControls, "Scan language");
        DictionaryHeading.Text = SectionTitle(DictionaryControls, "Offline dictionary");
    }

    private static string SectionTitle(View section, string title) =>
        $"{(section.IsVisible ? "▾" : "▸")} {UiLanguage.Get(title)}";

    private async Task RefreshPackagesAsync()
    {
        PackageHeading.Text = UiLanguage.Get("Downloaded packages");
        PackageList.Clear();
        OcrPackages.Clear();
        foreach (var language in LanguageRegistry.Default.All)
        foreach (var package in language.Packages.Where(item => !item.Bundled && item.Url != null)
            .SelectMany(PackageVersions))
        {
#if ANDROID
            if (package.Type == ResourcePackageType.Ocr) continue;
#endif
            var state = await ResourcePackageManager.Default.GetStateAsync(package);
            if (state.Status == PackageStatus.NotInstalled) continue;
            var remove = new Button { Text = UiLanguage.Get("Remove"), IsEnabled = !managingPackage };
            remove.Clicked += async (_, _) => await RemovePackageAsync(package, language.Name);
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            string label = package.Type == ResourcePackageType.Dictionary ? DictionaryPair(package) : language.Name;
            string packageName = package.Type == ResourcePackageType.Dictionary && package.Id == "dictionary-de-uk"
                ? $"{label} · v{package.Version}" : $"{label} · {package.FileName}";
            row.Add(new Label { Text = $"{packageName} · {FormatBytes(state.Bytes)}",
                VerticalOptions = LayoutOptions.Center });
            row.Add(remove, 1);
            (package.Type == ResourcePackageType.Ocr ? OcrPackages : PackageList).Add(row);
        }
        PackageHeading.IsVisible = PackageList.Count > 0;
        UpdateScanChoice();
    }

    private static IEnumerable<ResourcePackageDefinition> PackageVersions(ResourcePackageDefinition package)
    {
        yield return package;
        string versionDirectory = Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!;
        string directory = Path.GetDirectoryName(versionDirectory)!;
        if (!Directory.Exists(directory)) yield break;
        foreach (string versionPath in Directory.EnumerateDirectories(directory))
        {
            string version = Path.GetFileName(versionPath);
            if (version == package.Version) continue;
            string? path = package.Type == ResourcePackageType.Dictionary
                ? Directory.EnumerateFiles(versionPath).FirstOrDefault(file =>
                    file.EndsWith(".jsonl.gz", StringComparison.OrdinalIgnoreCase) ||
                    file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                : Path.Combine(versionPath, package.FileName);
            if (path == null || !File.Exists(path)) continue;
            yield return package with { Version = version, FileName = Path.GetFileName(path), SizeBytes = null, Sha256 = "" };
        }
    }

    private async Task RemovePackageAsync(ResourcePackageDefinition package, string languageName)
    {
        if (managingPackage || offlineBusy) return;
        managingPackage = true;
        try
        {
            if (!await DisplayAlertAsync(languageName, UiLanguage.Get("Remove this downloaded package?"),
                UiLanguage.Get("Remove"), UiLanguage.Get("Cancel"))) return;
            if (package.Type == ResourcePackageType.Dictionary)
                await new DictionaryPackageInstaller().RemoveAsync(package);
            else
                await ResourcePackageManager.Default.RemoveAsync(package);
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
        LocalizeOfflineTranslation();
    }

    private async void ChangeSource(object? sender, EventArgs e)
    {
        if (!ready || Source.SelectedIndex < 0 || managingPackage || offlineBusy) return;
        TranslationLanguages.SetSource(sourceLanguages[Source.SelectedIndex].Code);
        UpdateScanChoice();
        await RefreshPairAsync();
    }

    private async void ChangeTarget(object? sender, EventArgs e)
    {
        if (!ready || Target.SelectedIndex < 0 || managingPackage || offlineBusy) return;
        TranslationLanguages.SetTarget(targetLanguages[Target.SelectedIndex].Code);
        await RefreshPairAsync();
    }

    private async Task RefreshPairAsync()
    {
        UpdateDictionaryChoice();
        OfflineResult.Text = "";
        UpdateOfflineSuggestions();
        await RefreshOfflineAsync();
    }

    private static ResourcePackageDefinition? SelectedDictionary()
    {
        var pair = TranslationLanguages.Current;
        return LanguageRegistry.Default.Find(pair.SourceLanguage)?.Packages.FirstOrDefault(item =>
            item.Type == ResourcePackageType.Dictionary && item.TargetLanguage == pair.TargetLanguage);
    }

    private static string DictionaryPair(ResourcePackageDefinition package) =>
        $"{(package.Id == "dictionary-de-uk" ? "Kaikki / Wiktionary · " : "")}{LanguageRegistry.Default.Find(package.SourceLanguage!)?.Name} → {LanguageRegistry.Default.Find(package.TargetLanguage!)?.Name}";

    private void UpdateDictionaryChoice()
    {
        AiAvailability.Text = UiLanguage.Get("Online AI providers");
        var package = SelectedDictionary();
        bool installed = package != null && (package.Bundled || DictionaryPackageInstaller.IsInstalled(package));
        InstallDictionary.IsVisible = package is { Bundled: false } && !installed;
        InstallDictionary.Text = package == null ? "" :
            $"{UiLanguage.Get(installed ? "Remove dictionary" : "Download dictionary")} · {DictionaryPair(package)}";
        string pairStatus = package == null ? UiLanguage.Get("No bilingual dictionary for this language pair")
            : installed ? $"{DictionaryPair(package)} · {UiLanguage.Get(package.Bundled ? "Sample dictionary included" : "Dictionary installed")}"
            : DictionaryPair(package);
        var source = LanguageRegistry.Default.Find(TranslationLanguages.Current.SourceLanguage);
        bool hasSourceDictionary = source?.Packages.Any(item => item.Type == ResourcePackageType.Dictionary &&
            item.Bundled && item.TargetLanguage == "und") == true;
        DictionaryStatus.Text = hasSourceDictionary
            ? $"Kaikki / Wiktionary · {source!.Name} · {UiLanguage.Get("Included in app")}\n{pairStatus}"
            : pairStatus;
    }

    private async void InstallSelectedDictionary(object? sender, EventArgs e)
    {
        if (SelectedDictionary() is not { Bundled: false } package) return;
        if (DictionaryPackageInstaller.IsInstalled(package))
            await RemovePackageAsync(package, DictionaryPair(package));
        else await PrepareSelectedDictionaryAsync();
    }

    private async Task PrepareSelectedDictionaryAsync()
    {
        if (managingPackage || offlineBusy) return;
        var dictionary = SelectedDictionary();
        if (dictionary == null || dictionary.Bundled) return;
        managingPackage = true;
        Target.IsEnabled = Source.IsEnabled = Install.IsEnabled = PackageList.IsEnabled = InstallDictionary.IsEnabled = false;
        try
        {
            string label = DictionaryPair(dictionary);
            var state = await ResourcePackageManager.Default.GetStateAsync(dictionary, verifyHash: true);
            if (state.Status != PackageStatus.Installed && !await DisplayAlertAsync(label,
                $"{UiLanguage.Get("Download dictionary?")} {FormatBytes(dictionary.SizeBytes ?? 0)}",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            DictionaryStatus.IsVisible = true;
            DictionaryStatus.Text = UiLanguage.Get("Preparing language…");
            DictionaryProgress.Progress = 0;
            DictionaryProgress.IsVisible = state.Status != PackageStatus.Installed;
            var progress = new Progress<PackageProgress>(value =>
            {
                if (!DictionaryProgress.IsVisible) return;
                DictionaryProgress.Progress = (value.Percentage ?? 0) / 100;
                DictionaryStatus.Text = value.Percentage is double percent
                    ? $"{label} · {FormatBytes(value.BytesReceived)} · {percent:0}%"
                    : $"{label} · {FormatBytes(value.BytesReceived)}";
            });
            var importing = new Progress<long>(count =>
            {
                if (!managingPackage) return;
                DictionaryProgress.IsVisible = false;
                DictionaryStatus.Text = $"{UiLanguage.Get("Preparing language…")} · {count:N0}";
            });
            await new DictionaryPackageInstaller().EnsureInstalledAsync(dictionary, progress, importing);
        }
        catch (Exception)
        {
            await DisplayAlertAsync(UiLanguage.Get("Download dictionary"), UiLanguage.Get("Language download failed. Try again."), "OK");
        }
        finally
        {
            managingPackage = false;
            Target.IsEnabled = Source.IsEnabled = Install.IsEnabled = PackageList.IsEnabled = InstallDictionary.IsEnabled = true;
            DictionaryProgress.IsVisible = false;
            UpdateDictionaryChoice();
            await RefreshPackagesAsync();
        }
    }

    private void UpdateScanChoice() // Distinguishes downloads from installed models
    {
        if (!ready) return;
        var language = ScanLanguages.Current;
#if ANDROID
        OcrHeading.IsVisible = language == null;
#else
        OcrHeading.IsVisible = language == null || !language.Package.Bundled || OcrPackages.Count > 0;
#endif
        if (!OcrHeading.IsVisible) OcrControls.IsVisible = false;
        bool installed = language != null && ScanLanguages.Available(language);
        Install.IsVisible = language != null && !installed;
        Install.Text = UiLanguage.Get("Download OCR package");
        if (language == null)
        {
            LanguageStatus.Text = UiLanguage.Get("Image recognition is unavailable for this source language");
            return;
        }
#if ANDROID
        LanguageStatus.Text = UiLanguage.Get("Built-in Latin text recognition") + " · " + UiLanguage.Get("Included in app");
#else
        LanguageStatus.Text = installed ? UiLanguage.Get("Ready offline") : "";
#endif
    }

    private async void InstallLanguage(object? sender, EventArgs e) // Activates an offline scan language
    {
        if (ScanLanguages.Current is not { } language || managingPackage || offlineBusy) return;
        managingPackage = true;
        Source.IsEnabled = Target.IsEnabled = Install.IsEnabled = false;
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
            UpdateScanChoice();
            UpdateDictionaryChoice();
        }
        catch (Exception) { LanguageStatus.Text = UiLanguage.Get("Language download failed. Try again."); }
        finally
        {
            managingPackage = false;
            Source.IsEnabled = Target.IsEnabled = Install.IsEnabled = true;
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
