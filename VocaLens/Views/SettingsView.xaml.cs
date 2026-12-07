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
    private readonly Dictionary<string, PageHeader.MenuItem> categoryItems = [];
    private string? activeCategory;

    internal SettingsView(ScannerViewModel model) // Opens provider preferences
    {
        this.model = model;
        InitializeComponent();
        CheckUpdates.IsVisible = AppUpdates.Supported;
        PageHeader.Attach(this, model, showHeader: false);
        BindingContext = model;
        OnlineProviders.ItemsSource = model.Providers.ToArray();
        OnlineProviders.SelectedIndex = model.Providers.ToList().IndexOf(model.SelectedProvider);
        if (OperatingSystem.IsWindows()) SetUpDesktopMenu();
        else AppearancePaneTitle.IsVisible = LanguagesPaneTitle.IsVisible = SupportPaneTitle.IsVisible = AboutPaneTitle.IsVisible = false; // The phone header shows it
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
        SettingsScroll.SizeChanged += (_, _) => ArrangeRows();
        _ = RefreshKeyStatusAsync();
    }

    private bool? rowsWide;

    // Windows 11 style rows: the control sits beside its title when there is room, under it when there is not.
    // The content keeps one width on every page so pages no longer jump between narrow and wide.
    private void ArrangeRows()
    {
        double available = SettingsScroll.Width;
        if (available <= 0) return;
        if (OperatingSystem.IsWindows()) SettingsContent.WidthRequest = Math.Min(860, available);
        bool wide = Math.Min(860, available) >= 600;
        if (rowsWide == wide) return;
        rowsWide = wide;
        var rowStyle = (Style)Resources["SettingRow"];
        foreach (var row in Descendants(SettingsContent).OfType<Grid>().Where(grid => grid.Style == rowStyle))
        foreach (var control in row.Children.OfType<View>().Where(child =>
                     child is not Switch && Grid.GetRow(child) < 2 && (Grid.GetColumn(child) == 1 || Grid.GetRow(child) == 1)))
        {
            Grid.SetRow(control, wide ? 0 : 1);
            Grid.SetColumn(control, wide ? 1 : 0);
            Grid.SetColumnSpan(control, wide ? 1 : 2);
            control.Margin = wide ? 0 : new Thickness(0, 8, 0, 0);
            bool field = control is Picker or Entry;
            control.WidthRequest = wide && field ? 260 : -1;
            control.HorizontalOptions = field && !wide ? LayoutOptions.Fill : wide ? LayoutOptions.End : LayoutOptions.Start;
        }
    }

    private static IEnumerable<Element> Descendants(Element root)
    {
        foreach (var child in ((IElementController)root).LogicalChildren)
        {
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshPackagesAsync();
        await RefreshOfflineAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        model.RetryRedCards(); // Ollama or an API key may have been set up here
    }

    private void SetUpDesktopMenu()
    {
        activeCategory = "Appearance";
        var menu = PageHeader.CreateMenu(desktop: true);
        foreach (var (category, icon, key) in new[]
        {
            ("Appearance", "palette", "UiSettingsAppearance"),
            ("Languages", "language", "UiSettingsLanguagesTranslation"),
            ("Support", "support", "UiSettingsSupport"),
            ("About", "info", "UiSettingsAbout")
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
        SupportDetails.IsVisible = activeCategory == "Support";
        AboutDetails.IsVisible = activeCategory == "About";
        foreach (var (name, item) in categoryItems) item.Select(activeCategory == name);
        SettingsScroll.IsVisible = activeCategory != null;
        if (!OperatingSystem.IsWindows())
        {
            CategoryList.IsVisible = activeCategory == null;
            MobileSectionHeader.IsVisible = activeCategory != null;
            if (activeCategory is { } section)
                MobileSectionTitle.SetDynamicResource(Label.TextProperty,
                    section == "Languages" ? "UiSettingsLanguagesTranslation" : $"UiSettings{section}");
        }
        if (AppearanceDetails.IsVisible && AppearanceCard.Content == null) LoadAppearancePreview();
        ArrangeRows();
    }

    private void UpdateSectionTitles()
    {
        AppearanceSummary.Text = $"{UiLanguage.Get(VocaTheme.Names[VocaTheme.Selection])} · {UiLanguage.Get(VocaTheme.CardNames[VocaTheme.CardSelection])}";
        LanguagesSummary.Text = $"{InterfaceLanguage.SelectedItem} · {Source.SelectedItem} → {Target.SelectedItem} · {model.SelectedProvider}";
        AboutSummary.Text = $"{UiLanguage.Get("Version")} {AppInfo.Current.VersionString}";
        AboutVersion.Text = AboutSummary.Text;
        OfflineHeading.Text = UiLanguage.Get(OperatingSystem.IsWindows() ? "Local AI (Ollama)" : "Offline translation");
        OcrHeading.Text = UiLanguage.Get("Scan language");
        DictionaryHeading.Text = $"{UiLanguage.Get("Dictionaries")} · {Source.SelectedItem}";
    }

    // Every download appears exactly once with its own button: dictionaries for the language being learned in the
    // dictionary list, the scan and translation models in their rows, and anything for other languages below.
    private async Task RefreshPackagesAsync()
    {
        PackageHeading.Text = UiLanguage.Get("Downloads for other languages");
        var pair = TranslationLanguages.Current;
        var dictionaryRows = new List<View>();
        var otherRows = new List<View>();
        if (LanguageRegistry.Default.Find(pair.SourceLanguage) is { } source)
            foreach (var package in source.Packages.Where(item => item.Type == ResourcePackageType.Dictionary)
                .OrderBy(item => item.TargetLanguage == pair.TargetLanguage ? 0 : item.TargetLanguage == "und" ? 1 : 2))
                dictionaryRows.Add(await DictionaryRowAsync(package, source, pair));
        string? currentOcr = ScanLanguages.Current?.Package.Id;
        foreach (var language in LanguageRegistry.Default.All)
        foreach (var registered in language.Packages.Where(item => !item.Bundled && item.Url != null))
        foreach (var package in PackageVersions(registered))
        {
#if ANDROID
            if (package.Type == ResourcePackageType.Ocr) continue;
#endif
            bool shownAbove = package.Version == registered.Version &&
                ((package.Type == ResourcePackageType.Dictionary && package.SourceLanguage == pair.SourceLanguage) ||
                 package.Id == currentOcr);
            if (shownAbove) continue;
            var state = await ResourcePackageManager.Default.GetStateAsync(package);
            if (state.Status == PackageStatus.NotInstalled) continue;
            string label = package.Type == ResourcePackageType.Dictionary ? DictionaryPair(package) : language.Name;
            string kind = UiLanguage.Get(package.Type == ResourcePackageType.Ocr ? "Scan language" : "Offline dictionary");
            otherRows.Add(PackageRow(label, $"{kind} · v{package.Version} · {FormatBytes(state.Bytes)}",
                UiLanguage.Get("Remove"), false, async () => await RemovePackageAsync(package, label)));
        }
        DictionaryList.Clear();
        foreach (var row in dictionaryRows) DictionaryList.Add(row);
        PackageList.Clear();
        foreach (var row in otherRows) PackageList.Add(row);
        UpdateStorageSection();
        UpdateScanChoice();
    }

    private async Task<View> DictionaryRowAsync(ResourcePackageDefinition package, LanguageDefinition source, LanguagePair pair)
    {
        bool general = package.TargetLanguage == "und";
        string title = general ? $"Kaikki / Wiktionary · {source.Name}" : DictionaryPair(package);
        string what = UiLanguage.Get(general ? "Meanings, word forms and examples" : "Translations into this language");
        if (package.Bundled)
            return PackageRow(title, $"{what} · {UiLanguage.Get(package.Id.Contains("sample") ? "Sample dictionary included" : "Included in app")}", null, false, null);
        if (DictionaryPackageInstaller.IsInstalled(package))
        {
            var state = await ResourcePackageManager.Default.GetStateAsync(package);
            return PackageRow(title, $"{what} · {UiLanguage.Get("Installed")} · {FormatBytes(state.Bytes)}",
                UiLanguage.Get("Remove"), false, async () => await RemovePackageAsync(package, title));
        }
        string size = package.SizeBytes is long bytes and > 0 ? $" · {FormatBytes(bytes)}" : "";
        string suggested = package.TargetLanguage == pair.TargetLanguage ? $"{UiLanguage.Get("Recommended")} · " : "";
        return PackageRow(title, $"{suggested}{what}{size}", UiLanguage.Get("Download"), true,
            async () => await PrepareDictionaryAsync(package));
    }

    // One download row: what it is, its state and size, and at most one button (Download or Remove).
    private View PackageRow(string title, string detail, string? action, bool primary, Func<Task>? run)
    {
        var text = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        text.Add(new Label { Text = title, Style = (Style)Resources["RowTitle"] });
        text.Add(new Label { Text = detail, Style = (Style)Resources["RowHint"] });
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12, Padding = new Thickness(18, 10) };
        row.Add(text);
        if (action != null && run != null)
        {
            var button = new Button { Text = action, IsEnabled = !managingPackage && !offlineBusy,
                Style = (Style)Resources[primary ? "RowButton" : "SettingsSupportButton"], HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Center, Padding = new Thickness(14, 6) };
            SemanticProperties.SetDescription(button, $"{action} · {title}");
            button.Clicked += async (_, _) => await run();
            row.Add(button, 1);
        }
        return row;
    }

    private void UpdateStorageSection() => StorageSection.IsVisible = PackageList.Count > 0;

    private async void TryDictionary(object? sender, EventArgs e)
    {
        string text = DictionaryTryText.Text?.Trim() ?? "";
        if (text.Length == 0) return;
        var pair = TranslationLanguages.Current;
        DictionaryTryResult.IsVisible = true;
        DictionaryTryResult.Text = "…";
        try
        {
            var entries = await Task.Run(async () =>
            {
                var found = await SqliteDictionaryService.Default.LookupAsync(new(text, pair.SourceLanguage, pair.TargetLanguage, 3));
                return found.Count > 0 ? found
                    : await SqliteDictionaryService.Default.LookupAsync(new(text, pair.SourceLanguage, "und", 3));
            });
            DictionaryTryResult.Text = entries.Count == 0 ? UiLanguage.Get("Not found in the offline dictionaries.")
                : string.Join("\n", entries.Take(3).Select(entry =>
                {
                    string meaning = string.Join("; ", entry.Senses.Select(sense => sense.Translation ?? sense.Definition)
                        .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().Take(3));
                    string kind = string.IsNullOrWhiteSpace(entry.PartOfSpeech) ? "" : $" ({entry.PartOfSpeech})";
                    return $"{entry.Headword}{kind}: {meaning}";
                }));
        }
        catch (Exception)
        {
            DictionaryTryResult.Text = UiLanguage.Get("Not found in the offline dictionaries.");
        }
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
        Themes.ItemsSource = VocaTheme.Names.Select(UiLanguage.Get).ToArray();
        Themes.SelectedIndex = VocaTheme.Selection;
        InterfaceFont.ItemsSource = VocaTheme.FontNames.Select(UiLanguage.Get).ToArray();
        InterfaceFont.SelectedIndex = VocaTheme.FontSelection;
        CardColor.ItemsSource = VocaTheme.CardNames.Select(UiLanguage.Get).ToArray();
        CardColor.SelectedIndex = VocaTheme.CardSelection;
    }

    private void LoadAppearancePreview()
    {
        CardDraft[] saved = model.Library
            .Where(card => !string.IsNullOrWhiteSpace(card.Translation) && card.HasLearningDetails)
            .OrderByDescending(card => (card.DictionaryExamples.Count > 0) || card.Examples.Count > 0)
            .Take(3).ToArray();
        if (saved.Length == 0)
        {
            saved =
            [
                new CardDraft(CardType.Word, "Haus", [])
                {
                    PartOfSpeech = "noun", Article = "das", Plural = "Häuser", Genitive = "Hauses",
                    SourceLanguage = "de", TranslationLanguage = "fa", Translation = "خانه",
                    Definition = "house, building", DefinitionLanguage = "en",
                    DictionaryExamples = [new("In dem Haus haben wir mal gewohnt.", "We used to live in that house.", "de", "en")],
                    DictionaryForms = [new("Hauses", (string[])["genitive"]), new("Häuser", (string[])["plural"])],
                    GrammarTags = ["neuter", "strong"], DictionarySourceUrl = "https://en.wiktionary.org/wiki/Haus"
                },
                new CardDraft(CardType.Word, "geben", [])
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
        AppearanceCard.Content = CardsView.CreateAppearancePreview(this, model, saved);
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
        UpdateSectionTitles();
        UpdateDictionaryChoice();
        OfflineResult.Text = "";
        DictionaryTryResult.IsVisible = false;
        UpdateOfflineSuggestions();
        await RefreshPackagesAsync();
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
        var pair = TranslationLanguages.Current;
        string from = LanguageRegistry.Default.Find(pair.SourceLanguage)?.Name ?? pair.SourceLanguage;
        string to = LanguageRegistry.Default.Find(pair.TargetLanguage)?.Name ?? pair.TargetLanguage;
        DictionaryStatus.Text = SelectedDictionary() != null
            ? UiLanguage.Get("Words are looked up here first, without internet.")
            : $"{from} → {to}: {UiLanguage.Get("No dictionary for this pair yet. Translations come from offline translation or AI.")}";
    }

    private async Task PrepareDictionaryAsync(ResourcePackageDefinition dictionary)
    {
        if (managingPackage || offlineBusy || dictionary.Bundled) return;
        managingPackage = true;
        Target.IsEnabled = Source.IsEnabled = Install.IsEnabled = StorageSection.IsEnabled = DictionaryList.IsEnabled = false;
        try
        {
            string label = DictionaryPair(dictionary);
            var state = await ResourcePackageManager.Default.GetStateAsync(dictionary, verifyHash: true);
            if (state.Status != PackageStatus.Installed && !await DisplayAlertAsync(label,
                $"{UiLanguage.Get("Download dictionary?")} {FormatBytes(dictionary.SizeBytes ?? 0)}",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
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
            Target.IsEnabled = Source.IsEnabled = Install.IsEnabled = StorageSection.IsEnabled = DictionaryList.IsEnabled = true;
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
        OcrHeading.IsVisible = language == null || !language.Package.Bundled;
#endif
        bool installed = language != null && ScanLanguages.Available(language);
        Install.IsVisible = language != null && !installed;
        RemoveOcr.IsVisible = language is { Package.Bundled: false } && installed;
        Install.Text = UiLanguage.Get("Download");
        if (language == null)
        {
            LanguageStatus.Text = UiLanguage.Get("Image recognition is unavailable for this source language");
            return;
        }
#if ANDROID
        LanguageStatus.Text = UiLanguage.Get("Built-in Latin text recognition") + " · " + UiLanguage.Get("Included in app");
#else
        LanguageStatus.Text = UiLanguage.Get(installed ? "Ready offline" : "Needed to read text from photos in this language.");
#endif
    }

    private async void RemoveScanLanguage(object? sender, EventArgs e)
    {
        if (ScanLanguages.Current is { Package.Bundled: false } language)
            await RemovePackageAsync(language.Package, LanguageRegistry.Default.Find(language.Package.SourceLanguage ?? "")?.Name ?? language.Package.Id);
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
        if (OnlineProviders.SelectedItem is string provider) model.SelectedProvider = provider;
        Key.Text = string.Empty;
        UpdateSectionTitles();
        _ = RefreshKeyStatusAsync();
    }

    // Shows whether a key is already saved, so the key field never looks empty and unexplained.
    private async Task RefreshKeyStatusAsync()
    {
        string provider = model.SelectedProvider;
        bool saved;
        try { saved = !string.IsNullOrEmpty(await SecureStorage.Default.GetAsync("provider.key." + provider)); }
        catch (Exception) { KeyStatus.Text = UiLanguage.Get("Secure storage unavailable"); return; }
        if (provider != model.SelectedProvider) return;
        KeyStatus.Text = saved ? $"{provider} · {UiLanguage.Get("Key saved")}" : UiLanguage.Get("No key saved yet.");
        ForgetKeyButton.IsVisible = saved;
        GetKey.IsVisible = KeySite(provider) != null;
    }

    private static string? KeySite(string provider) => provider switch
    {
        "Google Gemini" => "https://aistudio.google.com/apikey",
        "OpenAI" => "https://platform.openai.com/api-keys",
        _ => null
    };

    private async void OpenKeySite(object? sender, EventArgs e)
    {
        if (KeySite(model.SelectedProvider) is { } site) await Launcher.Default.OpenAsync(site);
    }

    private async void OpenOllamaSite(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync("https://ollama.com/download");

    private async void SaveKey(object? sender, EventArgs e) // Stores a provider credential
    {
        if (string.IsNullOrWhiteSpace(Key.Text)) return;
        var provider = model.SelectedProvider;
        try
        {
            await SecureStorage.Default.SetAsync("provider.key." + provider, Key.Text.Trim());
            Key.Text = string.Empty;
            await RefreshKeyStatusAsync();
        }
        catch (Exception) { KeyStatus.Text = UiLanguage.Get("Secure storage unavailable"); }
    }

    private void ForgetKey(object? sender, EventArgs e) // Removes the stored credential
    {
        try
        {
            SecureStorage.Default.Remove("provider.key." + model.SelectedProvider);
            Key.Text = string.Empty;
            _ = RefreshKeyStatusAsync();
        }
        catch (Exception) { KeyStatus.Text = UiLanguage.Get("Secure storage unavailable"); }
    }
}
