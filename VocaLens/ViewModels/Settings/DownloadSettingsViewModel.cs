using System.Collections.ObjectModel;
using System.Windows.Input;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Packages;
using VocaLens.Services.Translation;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>One downloaded package in the settings list, with a Remove button.</summary>
internal sealed class PackageRow(string text, ICommand removeCommand)
{
    /// <summary>Package name and size.</summary>
    public string Text { get; } = text;

    /// <summary>Text of the button.</summary>
    public string RemoveText => UiLanguage.Get("Remove");

    /// <summary>Removes the package after asking the user.</summary>
    public ICommand RemoveCommand { get; } = removeCommand;
}

/// <summary>
/// Downloads of the settings page: the OCR package for the scan language, the bilingual dictionary
/// for the language pair, and the list of downloaded packages.
/// </summary>
internal sealed class DownloadSettingsViewModel : BaseViewModel
{
    private readonly ILanguageRegistry languages;
    private readonly IResourcePackageManager packageManager;
    private readonly IDictionaryPackageInstaller dictionaryInstaller;
    private readonly ILanguagePackageStatus packageStatus;
    private readonly IUserDialogs dialogs;
    private readonly SettingsWork work;
    private string scanStatus = "";
    private double scanProgress;
    private bool showScanProgress;
    private string dictionaryStatus = "";
    private double dictionaryProgress;
    private bool showDictionaryProgress;

    private readonly ITranslationLanguages translationLanguages;
    private readonly IScanLanguages scanLanguages;

    internal DownloadSettingsViewModel(ILanguageRegistry languages, IResourcePackageManager packageManager,
        IDictionaryPackageInstaller dictionaryInstaller, ILanguagePackageStatus packageStatus,
        ITranslationLanguages translationLanguages, IScanLanguages scanLanguages, IUserDialogs dialogs, SettingsWork work)
    {
        this.translationLanguages = translationLanguages;
        this.scanLanguages = scanLanguages;
        this.languages = languages;
        this.packageManager = packageManager;
        this.dictionaryInstaller = dictionaryInstaller;
        this.packageStatus = packageStatus;
        this.dialogs = dialogs;
        this.work = work;
        DownloadScanPackageCommand = new RelayCommand(DownloadScanPackageAsync);
        DictionaryCommand = new RelayCommand(InstallOrRemoveDictionaryAsync);
        SourceDictionaryCommand = new RelayCommand(InstallOrRemoveSourceDictionaryAsync);
        work.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsIdle));
        UpdateScanChoice();
        UpdateDictionaryChoice();
    }

    /// <summary>True when no download runs; the buttons are locked otherwise.</summary>
    public bool IsIdle => work.IsIdle;

    // ---- Scan language (OCR) ----

    /// <summary>Heading of the OCR box.</summary>
    public string ScanHeading => UiLanguage.Get("Scan language");

    /// <summary>The OCR box is hidden when the scan language comes with the app and nothing was downloaded.</summary>
    public bool ShowScanSection { get; private set; }

    /// <summary>True when the OCR package can be downloaded.</summary>
    public bool ShowScanDownload { get; private set; }

    /// <summary>Text of the OCR download button.</summary>
    public string ScanDownloadText => UiLanguage.Get("Download OCR package");

    /// <summary>State of the OCR package, or download progress.</summary>
    public string ScanStatus { get => scanStatus; private set => Set(ref scanStatus, value, nameof(ScanStatus)); }

    /// <summary>OCR download progress from 0 to 1.</summary>
    public double ScanProgress { get => scanProgress; private set => Set(ref scanProgress, value, nameof(ScanProgress)); }

    /// <summary>True while the OCR package downloads.</summary>
    public bool ShowScanProgress { get => showScanProgress; private set => Set(ref showScanProgress, value, nameof(ShowScanProgress)); }

    /// <summary>Downloaded OCR packages.</summary>
    public ObservableCollection<PackageRow> ScanPackages { get; } = [];

    /// <summary>Downloads the OCR package of the scan language.</summary>
    public ICommand DownloadScanPackageCommand { get; }

    // ---- Dictionary ----

    /// <summary>Heading of the dictionary box.</summary>
    public string DictionaryHeading => UiLanguage.Get("Offline dictionary");

    /// <summary>True when the dictionary of the language pair can be downloaded.</summary>
    public bool ShowDictionaryButton { get; private set; }

    /// <summary>Text of the dictionary button.</summary>
    public string DictionaryButtonText { get; private set; } = "";

    /// <summary>Which dictionaries are ready for the language pair, or download progress.</summary>
    public string DictionaryStatus { get => dictionaryStatus; private set => Set(ref dictionaryStatus, value, nameof(DictionaryStatus)); }

    /// <summary>Dictionary download progress from 0 to 1.</summary>
    public double DictionaryProgress { get => dictionaryProgress; private set => Set(ref dictionaryProgress, value, nameof(DictionaryProgress)); }

    /// <summary>True while the dictionary downloads.</summary>
    public bool ShowDictionaryProgress { get => showDictionaryProgress; private set => Set(ref showDictionaryProgress, value, nameof(ShowDictionaryProgress)); }

    /// <summary>Downloads or removes the dictionary of the language pair.</summary>
    public ICommand DictionaryCommand { get; }

    /// <summary>True when the source language has a one-language dictionary (word types, forms, definitions).</summary>
    public bool ShowSourceDictionaryButton { get; private set; }

    /// <summary>Text of the button for the one-language dictionary: download (with size) or remove.</summary>
    public string SourceDictionaryButtonText { get; private set; } = "";

    /// <summary>Downloads or removes the one-language dictionary of the source language.</summary>
    public ICommand SourceDictionaryCommand { get; }

    // ---- Downloaded packages ----

    /// <summary>Heading above the list of downloaded packages.</summary>
    public string PackagesHeading => UiLanguage.Get("Downloaded packages");

    /// <summary>True when there are downloaded packages.</summary>
    public bool ShowPackages => Packages.Count > 0;

    /// <summary>Downloaded dictionaries and other packages.</summary>
    public ObservableCollection<PackageRow> Packages { get; } = [];

    /// <summary>Shows all texts in the new app language.</summary>
    internal void Localize()
    {
        UpdateScanChoice();
        UpdateDictionaryChoice();
        OnAllPropertiesChanged();
    }

    /// <summary>Reads which packages are on the device and fills the lists.</summary>
    internal async Task RefreshPackagesAsync()
    {
        var packages = new List<PackageRow>();
        var scanPackages = new List<PackageRow>();
        foreach (var language in languages.All)
        foreach (var package in language.Packages.Where(item => !item.Bundled && item.Url != null).SelectMany(PackageVersions))
        {
#if ANDROID
            if (package.Type == ResourcePackageType.Ocr) continue;
#endif
            var state = await packageManager.GetStateAsync(package);
            if (state.Status == PackageStatus.NotInstalled) continue;
            string label = package.Type == ResourcePackageType.Dictionary ? packageStatus.DictionaryName(package) : language.Name;
            string packageName = package.Type == ResourcePackageType.Dictionary && package.Id == "dictionary-de-uk"
                ? $"{label} · v{package.Version}" : $"{label} · {package.FileName}";
            var row = new PackageRow($"{packageName} · {LanguagePackageStatus.FormatBytes(state.Bytes)}",
                new RelayCommand(() => RemovePackageAsync(package, language.Name)));
            (package.Type == ResourcePackageType.Ocr ? scanPackages : packages).Add(row);
        }
        Replace(Packages, packages);
        Replace(ScanPackages, scanPackages);
        OnPropertyChanged(nameof(ShowPackages));
        UpdateScanChoice();
    }

    /// <summary>Updates the OCR box for the current source language.</summary>
    internal void UpdateScanChoice()
    {
        var language = scanLanguages.Current;
#if ANDROID
        ShowScanSection = language == null;
#else
        ShowScanSection = language == null || !language.Package.Bundled || ScanPackages.Count > 0;
#endif
        bool installed = language != null && scanLanguages.Available(language);
        ShowScanDownload = language != null && !installed;
        if (language == null)
            ScanStatus = UiLanguage.Get("Image recognition is unavailable for this source language");
        else
#if ANDROID
            ScanStatus = UiLanguage.Get("Built-in Latin text recognition") + " · " + UiLanguage.Get("Included in app");
#else
            ScanStatus = installed ? UiLanguage.Get("Ready offline") : "";
#endif
        OnPropertyChanged(nameof(ShowScanSection));
        OnPropertyChanged(nameof(ShowScanDownload));
    }

    /// <summary>Updates the dictionary box for the current language pair.</summary>
    internal void UpdateDictionaryChoice()
    {
        var pair = translationLanguages.Current;
        var package = packageStatus.DictionaryFor(pair);
        bool installed = package != null && packageStatus.IsDictionaryReady(package);
        ShowDictionaryButton = package is { Bundled: false } && !installed;
        DictionaryButtonText = package == null ? "" :
            $"{UiLanguage.Get(installed ? "Remove dictionary" : "Download dictionary")} · {packageStatus.DictionaryName(package)}";
        string pairStatus = package == null ? UiLanguage.Get("No bilingual dictionary for this language pair")
            : installed ? $"{packageStatus.DictionaryName(package)} · {UiLanguage.Get(package.Bundled ? "Sample dictionary included" : "Dictionary installed")}"
            : packageStatus.DictionaryName(package);
        var source = languages.Find(pair.SourceLanguage);
        var sourceDictionary = packageStatus.SourceDictionaryFor(pair.SourceLanguage);
        bool sourceReady = packageStatus.HasBuiltInSourceDictionary(pair.SourceLanguage);
        string sourceName = $"Kaikki / Wiktionary · {source?.Name}";
        if (sourceDictionary == null)
            DictionaryStatus = pairStatus;
        else
            DictionaryStatus = $"{sourceName} · {UiLanguage.Get(sourceReady ? "Installed" : "Not downloaded")}\n{pairStatus}";

        // The one-language dictionary can be downloaded or removed. A copy inside the app cannot be removed.
        ShowSourceDictionaryButton = sourceDictionary is { Bundled: false };
        if (sourceReady)
            SourceDictionaryButtonText = $"{UiLanguage.Get("Remove dictionary")} · {sourceName}";
        else
            SourceDictionaryButtonText = $"{UiLanguage.Get("Download dictionary")} · {sourceName} · " +
                LanguagePackageStatus.FormatBytes(sourceDictionary?.SizeBytes ?? 0);
        OnPropertyChanged(nameof(ShowDictionaryButton));
        OnPropertyChanged(nameof(DictionaryButtonText));
        OnPropertyChanged(nameof(ShowSourceDictionaryButton));
        OnPropertyChanged(nameof(SourceDictionaryButtonText));
    }

    private async Task InstallOrRemoveSourceDictionaryAsync()
    {
        var package = packageStatus.SourceDictionaryFor(translationLanguages.Current.SourceLanguage);
        if (package is not { Bundled: false }) return;
        string name = $"Kaikki / Wiktionary · {languages.Find(package.SourceLanguage!)?.Name}";
        if (DictionaryPackageInstaller.IsInstalled(package))
            await RemovePackageAsync(package, name);
        else
            await DownloadDictionaryAsync(package);
    }

    private async Task InstallOrRemoveDictionaryAsync()
    {
        if (packageStatus.DictionaryFor(translationLanguages.Current) is not { Bundled: false } package) return;
        if (DictionaryPackageInstaller.IsInstalled(package))
            await RemovePackageAsync(package, packageStatus.DictionaryName(package));
        else await DownloadDictionaryAsync(package);
    }

    private async Task DownloadDictionaryAsync(ResourcePackageDefinition dictionary)
    {
        if (work.IsBusy) return;
        work.IsDownloading = true;
        try
        {
            string label = packageStatus.DictionaryName(dictionary);
            var state = await packageManager.GetStateAsync(dictionary, verifyHash: true);
            if (state.Status != PackageStatus.Installed && !await dialogs.ConfirmAsync(label,
                $"{UiLanguage.Get("Download dictionary?")} {LanguagePackageStatus.FormatBytes(dictionary.SizeBytes ?? 0)}",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            DictionaryStatus = UiLanguage.Get("Preparing language…");
            DictionaryProgress = 0;
            ShowDictionaryProgress = state.Status != PackageStatus.Installed;
            var progress = new Progress<PackageProgress>(value =>
            {
                if (!ShowDictionaryProgress) return;
                DictionaryProgress = (value.Percentage ?? 0) / 100;
                DictionaryStatus = value.Percentage is double percent
                    ? $"{label} · {LanguagePackageStatus.FormatBytes(value.BytesReceived)} · {percent:0}%"
                    : $"{label} · {LanguagePackageStatus.FormatBytes(value.BytesReceived)}";
            });
            var importing = new Progress<long>(count =>
            {
                if (!work.IsDownloading) return;
                ShowDictionaryProgress = false;
                DictionaryStatus = $"{UiLanguage.Get("Preparing language…")} · {count:N0}";
            });
            await dictionaryInstaller.EnsureInstalledAsync(dictionary, progress, importing);
        }
        catch (Exception)
        {
            await dialogs.ShowMessageAsync(UiLanguage.Get("Download dictionary"), UiLanguage.Get("Language download failed. Try again."));
        }
        finally
        {
            work.IsDownloading = false;
            ShowDictionaryProgress = false;
            UpdateDictionaryChoice();
            await RefreshPackagesAsync();
        }
    }

    private async Task DownloadScanPackageAsync()
    {
        if (scanLanguages.Current is not { } language || work.IsBusy) return;
        work.IsDownloading = true;
        ScanProgress = 0;
        ShowScanProgress = !scanLanguages.Available(language);
        ScanStatus = UiLanguage.Get("Preparing language…");
        try
        {
            var progress = new Progress<PackageProgress>(value =>
            {
                if (value.Percentage is double percent)
                {
                    ScanProgress = percent / 100d;
                    ScanStatus = $"{LanguagePackageStatus.FormatBytes(value.BytesReceived)} / {LanguagePackageStatus.FormatBytes(value.TotalBytes!.Value)} · {percent:0}%";
                }
                else ScanStatus = LanguagePackageStatus.FormatBytes(value.BytesReceived);
            });
            await scanLanguages.PrepareAsync(language, true, progress);
            UpdateScanChoice();
            UpdateDictionaryChoice();
        }
        catch (Exception) { ScanStatus = UiLanguage.Get("Language download failed. Try again."); }
        finally
        {
            work.IsDownloading = false;
            ShowScanProgress = false;
            await RefreshPackagesAsync();
        }
    }

    private async Task RemovePackageAsync(ResourcePackageDefinition package, string languageName)
    {
        if (work.IsBusy) return;
        work.IsDownloading = true;
        try
        {
            if (!await dialogs.ConfirmAsync(languageName, UiLanguage.Get("Remove this downloaded package?"),
                UiLanguage.Get("Remove"), UiLanguage.Get("Cancel"))) return;
            if (package.Type == ResourcePackageType.Dictionary)
                await dictionaryInstaller.RemoveAsync(package);
            else
                await packageManager.RemoveAsync(package);
            UpdateScanChoice();
        }
        catch (IOException)
        {
            await dialogs.ShowMessageAsync(languageName, UiLanguage.Get("Could not remove the package."));
        }
        finally
        {
            work.IsDownloading = false;
            UpdateDictionaryChoice();
            await RefreshPackagesAsync();
        }
    }

    // The current version of a package and older versions still on disk.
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

    private static void Replace(ObservableCollection<PackageRow> target, List<PackageRow> rows)
    {
        target.Clear();
        foreach (var row in rows) target.Add(row);
    }

    private void Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
}
