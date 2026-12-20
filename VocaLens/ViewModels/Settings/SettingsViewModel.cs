using VocaLens.Services.AiApps;
using System.ComponentModel;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Ai;
using VocaLens.Services.Cards;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Packages;
using VocaLens.Services.Storage;
using VocaLens.Services.Translation;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>
/// The settings page. It holds one view model per part (appearance, languages, downloads, offline models, support),
/// the online AI settings, and which section is open.
/// </summary>
internal sealed class SettingsViewModel : BaseViewModel
{
    /// <summary>Names of the settings sections.</summary>
    internal static readonly string[] Sections = ["Appearance", "Languages", "Translation", "Support", "About"];

    private readonly IAiProviderSettings aiSettings;
    private readonly IAppStatus status;
    private readonly ICardLibrary library;
    private readonly ICardAiQueue aiQueue;
    private string? openSection;
    private string keyText = "";
    private string keyStatus = "";

    public SettingsViewModel(IAiProviderSettings aiSettings, IAppStatus status, ICardLibrary library, ILanguageRegistry languages,
        IResourcePackageManager packageManager, IDictionaryPackageInstaller dictionaryInstaller,
        ILanguagePackageStatus packageStatus, IUserDialogs dialogs, IVocaTheme theme,
        ITranslationLanguages translationLanguages, IScanLanguages scanLanguages, IOfflineTranslation offlineTranslation,
        IAppDiagnostics diagnostics, IAppUpdates appUpdates, IFeedbackEmail feedbackEmail, ICardAiQueue aiQueue,
        IAiAppConnector aiAppConnector)
    {
        this.aiQueue = aiQueue;
        this.aiSettings = aiSettings;
        this.status = status;
        this.library = library;
        Work = new SettingsWork();
        Appearance = new AppearanceSettingsViewModel(theme);
        Languages = new LanguageSettingsViewModel(languages, translationLanguages, Work);
        Downloads = new DownloadSettingsViewModel(languages, packageManager, dictionaryInstaller, packageStatus,
            translationLanguages, scanLanguages, dialogs, Work);
        Offline = new OfflineTranslationSettingsViewModel(languages, translationLanguages, offlineTranslation, diagnostics,
            dialogs, Work);
        Support = new SupportSettingsViewModel(dialogs, appUpdates, diagnostics, feedbackEmail);
        AiApps = new AiAppsSettingsViewModel(aiAppConnector, dialogs);
        aiSettings.PropertyChanged += Forward;
        status.PropertyChanged += Forward;
        Languages.PairChanged += async (_, sourceChanged) =>
        {
            if (sourceChanged) Downloads.UpdateScanChoice();
            Downloads.UpdateDictionaryChoice();
            await Offline.PairChangedAsync();
        };
        Languages.InterfaceLanguageChanged += (_, _) =>
        {
            Appearance.Localize();
            Downloads.Localize();
            Offline.Localize();
            AiApps.Localize();
            OnPropertyChanged(nameof(AiProvidersHeading));
        };
    }

    /// <summary>Shared "something is running" flags.</summary>
    internal SettingsWork Work { get; }

    /// <summary>Theme, font and card color.</summary>
    public AppearanceSettingsViewModel Appearance { get; }

    /// <summary>App language and translation languages.</summary>
    public LanguageSettingsViewModel Languages { get; }

    /// <summary>OCR package, dictionary and downloaded packages.</summary>
    public DownloadSettingsViewModel Downloads { get; }

    /// <summary>Offline translation models.</summary>
    public OfflineTranslationSettingsViewModel Offline { get; }

    /// <summary>Updates, diagnostic log and feedback.</summary>
    public SupportSettingsViewModel Support { get; }

    /// <summary>Connection of AI apps on this computer to the card tools (Windows only).</summary>
    public AiAppsSettingsViewModel AiApps { get; }

    // ---- Open section ----

    /// <summary>The open section ("Appearance", "Languages", "Translation", "Support" or "About"), or null for the section list on phones.</summary>
    internal string? OpenSection
    {
        get => openSection;
        set
        {
            if (openSection == value) return;
            openSection = value;
            OnPropertyChanged(nameof(OpenSection));
            OnPropertyChanged(nameof(IsAppearanceOpen));
            OnPropertyChanged(nameof(IsLanguagesOpen));
            OnPropertyChanged(nameof(IsTranslationOpen));
            OnPropertyChanged(nameof(IsSupportOpen));
            OnPropertyChanged(nameof(IsAboutOpen));
            OnPropertyChanged(nameof(IsAnySectionOpen));
        }
    }

    public bool IsAppearanceOpen => OpenSection == "Appearance";
    public bool IsLanguagesOpen => OpenSection == "Languages";
    public bool IsTranslationOpen => OpenSection == "Translation";
    public bool IsSupportOpen => OpenSection == "Support";
    public bool IsAboutOpen => OpenSection == "About";

    // ---- About ----

    /// <summary>The installed app version, for example "Version 1.0.16".</summary>
    public string AboutVersion => $"{UiLanguage.Get("Version")} {AppInfo.Current.VersionString}";

    /// <summary>Address of the project page on GitHub.</summary>
    internal const string ProjectAddress = "https://github.com/zaherrezai/VocaLens";

    /// <summary>Opens the project page on GitHub in the browser.</summary>
    internal async Task OpenProjectPageAsync()
    {
        try
        {
            await Launcher.Default.OpenAsync(new Uri(ProjectAddress));
        }
        catch (Exception)
        {
            // No browser available: the address is also shown as text on the page.
        }
    }
    public bool IsAnySectionOpen => OpenSection != null;

    /// <summary>Short line under "Translation" in the section list: the chosen AI provider.</summary>
    public string TranslationSummary => SelectedProvider;

    /// <summary>
    /// Up to three saved cards with details for the appearance preview, or two built-in sample cards when there are none.
    /// </summary>
    internal Card[] PreviewCards()
    {
        Card[] saved = library.Cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Translation) && card.HasLearningDetails)
            .OrderByDescending(card => (card.DictionaryExamples.Count > 0) || card.Examples.Count > 0)
            .Take(3).ToArray();
        if (saved.Length > 0) return saved;
        return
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

    /// <summary>Reads the downloaded packages and checks the offline models; called when the page appears.</summary>
    internal async Task RefreshAsync()
    {
        await Downloads.RefreshPackagesAsync();
        await Offline.RefreshAsync();
    }

    /// <summary>
    /// Called when the page closes: Ollama or an API key may have been set up here,
    /// so red cards are sent to AI again.
    /// </summary>
    internal Task RetryRedCardsAsync() => aiQueue.RetryRedCardsAsync();

    // ---- Online AI ----

    /// <summary>Heading above the AI provider choices.</summary>
    public string AiProvidersHeading => UiLanguage.Get("Online AI providers");

    /// <summary>The online AI providers.</summary>
    public IReadOnlyList<string> Providers => aiSettings.Providers;

    /// <summary>The chosen provider. Cannot change while a card request is running.</summary>
    public string SelectedProvider
    {
        get => aiSettings.SelectedProvider;
        set
        {
            if (IsBusy || value == aiSettings.SelectedProvider) return;
            aiSettings.SelectedProvider = value;
            status.Message = $"{value} selected.";
            KeyText = KeyStatus = "";
        }
    }

    /// <summary>The model name of the chosen provider. Cannot change while a card request is running.</summary>
    public string SelectedModel
    {
        get => aiSettings.SelectedModel;
        set
        {
            if (!IsBusy) aiSettings.SelectedModel = value;
        }
    }

    /// <summary>The API key being typed. It is cleared after saving.</summary>
    public string KeyText
    {
        get => keyText;
        set
        {
            if (keyText == (value ?? "")) return;
            keyText = value ?? "";
            OnPropertyChanged(nameof(KeyText));
        }
    }

    /// <summary>Result of the last key action, for example "Key saved".</summary>
    public string KeyStatus
    {
        get => keyStatus;
        private set
        {
            if (keyStatus == value) return;
            keyStatus = value;
            OnPropertyChanged(nameof(KeyStatus));
        }
    }

    /// <summary>The last JSON answer from the AI provider.</summary>
    public string LastAiResponse => aiSettings.LastResponse;

    /// <summary>True while a card request is running.</summary>
    public bool IsBusy => status.IsBusy;

    /// <summary>True when no card request is running; the provider and model fields bind to this.</summary>
    public bool IsIdle => !status.IsBusy;

    /// <summary>Stores the typed API key for the chosen provider in secure storage.</summary>
    internal async Task SaveApiKeyAsync()
    {
        if (string.IsNullOrWhiteSpace(KeyText)) return;
        string provider = SelectedProvider;
        try
        {
            await aiSettings.SaveApiKeyAsync(KeyText);
            KeyText = "";
            KeyStatus = $"{provider} · {UiLanguage.Get("Key saved")}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            KeyStatus = UiLanguage.Get("Secure storage unavailable");
        }
    }

    /// <summary>Removes the stored API key of the chosen provider.</summary>
    internal void RemoveApiKey()
    {
        try
        {
            aiSettings.RemoveApiKey();
            KeyText = "";
            KeyStatus = UiLanguage.Get("Saved key removed");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            KeyStatus = UiLanguage.Get("Secure storage unavailable");
        }
    }

    private void Forward(object? sender, PropertyChangedEventArgs change)
    {
        switch (change.PropertyName)
        {
            case nameof(IAiProviderSettings.SelectedProvider):
                OnPropertyChanged(nameof(SelectedProvider));
                OnPropertyChanged(nameof(TranslationSummary));
                break;
            case nameof(IAiProviderSettings.SelectedModel):
                OnPropertyChanged(nameof(SelectedModel));
                break;
            case nameof(IAiProviderSettings.LastResponse):
                OnPropertyChanged(nameof(LastAiResponse));
                break;
            case nameof(IAppStatus.IsBusy):
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsIdle));
                break;
        }
    }
}
