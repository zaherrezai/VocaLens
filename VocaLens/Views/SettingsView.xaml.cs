using VocaLens.ViewModels;
using VocaLens.Services;
using VocaLens.Services.Packages;
using VocaLens.Services.Dictionaries;
using VocaLens.Models;
using VocaLens.Services.Translation;
using VocaLens.Services.Storage;

namespace VocaLens.Views;

/// <summary>Settings page: languages, appearance, online AI, offline models, downloads and support.</summary>
public partial class SettingsView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly SettingsViewModel model;
    private readonly ICardLibrary library;
    private readonly LanguageDefinition[] sourceLanguages = LanguageRegistry.Default.All
        .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationSource)).ToArray();
    private readonly LanguageDefinition[] targetLanguages = LanguageRegistry.Default.All
        .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
    private bool ready;
    private bool managingPackage;
    private readonly Dictionary<string, PageHeader.MenuItem> categoryItems = [];
    private string? activeCategory;

    internal SettingsView(IPageFactory pages, SettingsViewModel model, ICardLibrary library)
    {
        this.pages = pages;
        this.model = model;
        this.library = library;
        InitializeComponent();
        CheckUpdates.IsVisible = AppUpdates.Supported;
        PageHeader.Attach(this, pages, showHeader: false);
        BindingContext = model;
        OnlineProviders.ItemsSource = model.Providers.ToArray();
        OnlineProviders.SelectedIndex = Array.IndexOf(OnlineProviders.ItemsSource, model.SelectedProvider);
        if (OperatingSystem.IsWindows()) SetUpDesktopMenu();
        InterfaceLanguage.ItemsSource = UiLanguage.Codes.Select(code => LanguageRegistry.Default.Find(code)?.Name ?? code).ToArray();
        InterfaceLanguage.SelectedIndex = Array.IndexOf(UiLanguage.Codes, UiLanguage.Current);
        SetThemes();
        var pair = TranslationLanguages.Current;
        Source.ItemsSource = sourceLanguages.Select(language => language.Name).ToArray();
        Target.ItemsSource = targetLanguages.Select(language => language.Name).ToArray();
        Source.SelectedIndex = Array.FindIndex(sourceLanguages, language => language.Code == pair.SourceLanguage);
        Target.SelectedIndex = Array.FindIndex(targetLanguages, language => language.Code == pair.TargetLanguage);
        ready = true;
        ShowSection();
        UpdateScanChoice();
        UpdateDictionaryChoice();
        InitializeOfflineTranslation();
    }

    /// <inheritdoc/>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshPackagesAsync();
        await RefreshOfflineAsync();
    }

    private void SetUpDesktopMenu()
    {
        activeCategory = "Appearance";
        var menu = PageHeader.CreateMenu(desktop: true);
        foreach (var (category, icon, key) in new[]
        {
            ("Appearance", "edit", "UiSettingsAppearance"),
            ("Languages", "language", "UiSettingsLanguages"),
            ("Translation", "text", "UiCardTranslation"),
            ("Support", "settings", "UiSettingsSupport")
        })
        {
            var item = PageHeader.CreateMenuItem(icon, key, desktop: true);
            item.Target.Clicked += async (_, _) => await SelectCategoryAsync(category);
            categoryItems.Add(category, item);
            menu.RowDefinitions.Add(new RowDefinition(43));
            menu.Add(item.View, 0, menu.RowDefinitions.Count - 1);
        }
        DesktopMenu.Content = menu;
        CategoryList.IsVisible = false;
        DesktopMenu.IsVisible = DesktopDivider.IsVisible = true;
        SettingsWorkspace.RowDefinitions[0].Height = GridLength.Star;
        SettingsWorkspace.RowDefinitions[1].Height = new GridLength(0);
        SettingsWorkspace.ColumnDefinitions[0].Width = new GridLength(226);
        SettingsWorkspace.ColumnDefinitions.Add(new ColumnDefinition(1));
        SettingsWorkspace.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(DesktopDivider, 1);
        Grid.SetColumn(SettingsScroll, 2);
        Grid.SetRow(SettingsScroll, 0);
    }

    private async void OpenCategory(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string category }) await SelectCategoryAsync(category);
    }

    private async Task SelectCategoryAsync(string category)
    {
        activeCategory = category;
        ShowSection();
        await SettingsScroll.ScrollToAsync(0, 0, false);
    }

    private void ReturnToCategories(object? sender, EventArgs e) => CloseMobileSection();

    /// <inheritdoc/>
    protected override bool OnBackButtonPressed() => CloseMobileSection() || base.OnBackButtonPressed();

    private bool CloseMobileSection()
    {
        if (OperatingSystem.IsWindows() || activeCategory == null) return false;
        activeCategory = null;
        ShowSection();
        return true;
    }

    private void ResizeWorkspace(object? sender, EventArgs e)
    {
        if (!ready || !OperatingSystem.IsWindows()) return;
        bool expanded = SettingsWorkspace.Width >= 665;
        SettingsWorkspace.ColumnDefinitions[0].Width = new GridLength(expanded ? 226 : 62);
        foreach (var item in categoryItems.Values) item.Caption.IsVisible = expanded;
    }

    private void ShowSection()
    {
        AppearanceDetails.IsVisible = activeCategory == "Appearance";
        LanguagesDetails.IsVisible = activeCategory == "Languages";
        TranslationDetails.IsVisible = activeCategory == "Translation";
        SupportDetails.IsVisible = activeCategory == "Support";
        foreach (var (name, item) in categoryItems) item.Select(activeCategory == name);
        SettingsScroll.IsVisible = activeCategory != null;
        if (!OperatingSystem.IsWindows())
        {
            CategoryList.IsVisible = activeCategory == null;
            MobileSectionHeader.IsVisible = activeCategory != null;
            if (activeCategory is { } section)
                MobileSectionTitle.SetDynamicResource(Label.TextProperty,
                    section == "Translation" ? "UiCardTranslation" : $"UiSettings{section}");
        }
        if (AppearanceDetails.IsVisible && AppearanceCard.Content == null) LoadAppearancePreview();
    }

    private void UpdateSectionTitles()
    {
        AppearanceSummary.Text = $"{UiLanguage.Get(VocaTheme.Names[VocaTheme.Selection])} · {UiLanguage.Get(VocaTheme.CardNames[VocaTheme.CardSelection])}";
        LanguagesSummary.Text = $"{InterfaceLanguage.SelectedItem} · {Source.SelectedItem} → {Target.SelectedItem}";
        TranslationSummary.Text = model.SelectedProvider;
        OfflineHeading.Text = UiLanguage.Get("Offline models");
        OcrHeading.Text = UiLanguage.Get("Scan language");
        DictionaryHeading.Text = UiLanguage.Get("Offline dictionary");
    }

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

    /// <summary>Shows the saved appearance.</summary>
    private void SetThemes()
    {
        Themes.ItemsSource = VocaTheme.Names.Select(UiLanguage.Get).ToArray();
        Themes.SelectedIndex = VocaTheme.Selection;
        InterfaceFont.ItemsSource = VocaTheme.FontNames.Select(UiLanguage.Get).ToArray();
        InterfaceFont.SelectedIndex = VocaTheme.FontSelection;
        CardColor.ItemsSource = VocaTheme.CardNames.Select(UiLanguage.Get).ToArray();
        CardColor.SelectedIndex = VocaTheme.CardSelection;
    }

    private void LoadAppearancePreview()
    {
        Card[] saved = library.Cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Translation) && card.HasLearningDetails)
            .OrderByDescending(card => (card.DictionaryExamples.Count > 0) || card.Examples.Count > 0)
            .Take(3).ToArray();
        if (saved.Length == 0)
        {
            saved =
            [
                new Card(CardType.Word, "Haus", [])
                {
                    PartOfSpeech = "noun", Article = "das", Plural = "Häuser", Genitive = "Hauses",
                    SourceLanguage = "de", TranslationLanguage = "fa", Translation = "خانه",
                    Definition = "house, building", DefinitionLanguage = "en",
                    DictionaryExamples = [new("In dem Haus haben wir mal gewohnt.", "We used to live in that house.", "de", "en")],
                    DictionaryForms = [new("Hauses", (string[])["genitive"]), new("Häuser", (string[])["plural"])],
                    GrammarTags = ["neuter", "strong"], DictionarySourceUrl = "https://en.wiktionary.org/wiki/Haus"
                },
                new Card(CardType.Word, "geben", [])
                {
                    PartOfSpeech = "verb", SourceLanguage = "de", TranslationLanguage = "en", Translation = "to give",
                    Definition = "to give (changing ownership)", DefinitionLanguage = "en",
                    Praeteritum = "gab", PartizipII = "gegeben", AuxiliaryVerb = "haben",
                    DictionaryForms = [new("gibt", (string[])["present", "singular", "third-person"]), new("gab", (string[])["past"])],
                    DictionaryExamples = [new("Meine Frau hat mir eine neue Uhr gegeben.", "My wife gave me a new watch.", "de", "en")],
                    DictionarySourceUrl = "https://en.wiktionary.org/wiki/geben"
                }
            ];
        }
        AppearanceCard.Content = pages.CreateCardPreview(this, saved);
    }

    private void ChangePalette(object? sender, EventArgs e)
    {
        if (!ready || Themes.SelectedIndex < 0) return;
        VocaTheme.Select(Application.Current!, Themes.SelectedIndex);
        UpdateSectionTitles();
    }

    private void ChangeInterfaceFont(object? sender, EventArgs e)
    {
        if (ready && InterfaceFont.SelectedIndex >= 0)
            VocaTheme.SelectFont(Application.Current!, InterfaceFont.SelectedIndex);
    }

    private void ChangeCardColor(object? sender, EventArgs e)
    {
        if (!ready || CardColor.SelectedIndex < 0) return;
        VocaTheme.SelectCard(Application.Current!, CardColor.SelectedIndex);
        UpdateSectionTitles();
    }

    /// <summary>Changes the interface language.</summary>
    private void ChangeInterface(object? sender, EventArgs e)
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
        UpdateSectionTitles();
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

    /// <summary>Distinguishes downloads from installed models.</summary>
    private void UpdateScanChoice()
    {
        if (!ready) return;
        var language = ScanLanguages.Current;
#if ANDROID
        OcrHeading.IsVisible = language == null;
#else
        OcrHeading.IsVisible = language == null || !language.Package.Bundled || OcrPackages.Count > 0;
#endif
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

    /// <summary>Activates an offline scan language.</summary>
    private async void InstallLanguage(object? sender, EventArgs e)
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

    /// <summary>Clears key entry on provider change.</summary>
    private void ProviderChanged(object? sender, EventArgs e)
    {
        if (!ready) return;
        if (OnlineProviders.SelectedItem is { } provider) model.SelectedProvider = provider;
        Key.Text = KeyStatus.Text = string.Empty;
        UpdateSectionTitles();
    }

    /// <summary>Stores a provider credential.</summary>
    private async void SaveKey(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Key.Text)) return;
        var provider = model.SelectedProvider;
        if (await model.SaveApiKeyAsync(Key.Text))
        {
            Key.Text = string.Empty;
            KeyStatus.Text = $"{provider} · {UiLanguage.Get("Key saved")}";
        }
        else KeyStatus.Text = UiLanguage.Get("Secure storage unavailable");
    }

    /// <summary>Removes the stored credential.</summary>
    private void ForgetKey(object? sender, EventArgs e)
    {
        if (model.RemoveApiKey())
        {
            Key.Text = string.Empty;
            KeyStatus.Text = UiLanguage.Get("Saved key removed");
        }
        else KeyStatus.Text = UiLanguage.Get("Secure storage unavailable");
    }
}
