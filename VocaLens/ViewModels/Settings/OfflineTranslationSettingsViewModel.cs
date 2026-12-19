using System.Collections.ObjectModel;
using System.Windows.Input;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Translation;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>One offline translation model in the settings list, with a Download or Remove button.</summary>
internal sealed class OfflineModelRow(string text, string buttonText, ICommand command)
{
    /// <summary>Model name, provider and state.</summary>
    public string Text { get; } = text;

    /// <summary>"Download" or "Remove".</summary>
    public string ButtonText { get; } = buttonText;

    /// <summary>Downloads or removes the model after asking the user.</summary>
    public ICommand Command { get; } = command;
}

/// <summary>
/// Offline translation part of the settings page. On Android these are ML Kit models;
/// on Windows the user picks a local Ollama model.
/// </summary>
internal sealed class OfflineTranslationSettingsViewModel : BaseViewModel
{
    private readonly IUserDialogs dialogs;
    private readonly SettingsWork work;
    private readonly LanguageDefinition[] offlineLanguages;
    private IOfflineModelProvider[] suggestions = [];
    private string[] providerNames = [];
    private int providerIndex = -1;
    private int revision;
    private bool useOffline;
    private string status = "";
    private string result = "";
    private string testText = "";
    private bool showProviders, showDownload, showUseOffline, showTestRow, isWorking, canRefresh = true;

    private readonly ITranslationLanguages translationLanguages;
    private readonly IOfflineTranslation offlineTranslation;
    private readonly IAppDiagnostics diagnostics;

    internal OfflineTranslationSettingsViewModel(ILanguageRegistry languages, ITranslationLanguages translationLanguages,
        IOfflineTranslation offlineTranslation, IAppDiagnostics diagnostics, IUserDialogs dialogs, SettingsWork work)
    {
        this.translationLanguages = translationLanguages;
        this.offlineTranslation = offlineTranslation;
        this.diagnostics = diagnostics;
        this.dialogs = dialogs;
        this.work = work;
        offlineLanguages = languages.All.Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationSource) ||
            language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
        DownloadCommand = new RelayCommand(DownloadRequiredModelsAsync);
        TranslateCommand = new RelayCommand(TranslateTestTextAsync);
        work.PropertyChanged += (_, _) => OnPropertyChanged(nameof(ControlsEnabled));
        UpdateSuggestions();
    }

    private LanguagePair Pair => translationLanguages.Current;

    private IOfflineModelProvider? SelectedProvider =>
        providerIndex >= 0 && providerIndex < suggestions.Length ? suggestions[providerIndex] : null;

    /// <summary>Heading of the box.</summary>
    public string Heading => UiLanguage.Get("Offline models");

    /// <summary>Caption above the model choices.</summary>
#if WINDOWS
    public string ProviderLabel => UiLanguage.Get("Ollama model");
#else
    public string ProviderLabel => UiLanguage.Get("Suggested model");
#endif

    /// <summary>The model choices: suggested models, or "Off" and the local Ollama models on Windows.</summary>
    public string[] ProviderNames { get => providerNames; private set => Set(ref providerNames, value, nameof(ProviderNames)); }

    /// <summary>The chosen model.</summary>
    public int ProviderIndex
    {
        get => providerIndex;
        set
        {
            if (providerIndex == value) return;
            providerIndex = value;
            OnPropertyChanged(nameof(ProviderIndex));
            Result = "";
#if WINDOWS
            if (value < 0) return;
            OllamaTranslator.SelectedModel = value == 0 ? "" : ProviderNames[value];
            ShowOllamaSelection();
#else
            _ = RefreshAsync();
#endif
        }
    }

    /// <summary>True when there are model choices.</summary>
    public bool ShowProviders { get => showProviders; private set => Set(ref showProviders, value, nameof(ShowProviders)); }

    /// <summary>State of the chosen model.</summary>
    public string Status { get => status; private set => Set(ref status, value, nameof(Status)); }

    /// <summary>True when the required models are missing and can be downloaded.</summary>
    public bool ShowDownload { get => showDownload; private set => Set(ref showDownload, value, nameof(ShowDownload)); }

    /// <summary>Text of the download button.</summary>
    public string DownloadText => UiLanguage.Get("Download offline models");

    /// <summary>Downloads the models the chosen provider needs (Windows: reloads the Ollama models).</summary>
    public ICommand DownloadCommand { get; }

    /// <summary>True when the "use offline translation" switch is shown.</summary>
    public bool ShowUseOffline { get => showUseOffline; private set => Set(ref showUseOffline, value, nameof(ShowUseOffline)); }

    /// <summary>Caption of the switch.</summary>
    public string UseOfflineLabel => UiLanguage.Get("Use offline translation for cards");

    /// <summary>True when cards use the chosen offline model.</summary>
    public bool UseOffline
    {
        get => useOffline;
        set
        {
            if (useOffline == value) return;
            useOffline = value;
            OnPropertyChanged(nameof(UseOffline));
            if (SelectedProvider is { } provider) offlineTranslation.SetPreferred(Pair, value ? provider : null);
        }
    }

    /// <summary>True when the test box is shown.</summary>
    public bool ShowTestRow { get => showTestRow; private set => Set(ref showTestRow, value, nameof(ShowTestRow)); }

    /// <summary>Placeholder of the test box.</summary>
    public string TestPlaceholder => UiLanguage.Get("Text to translate");

    /// <summary>Tooltip of the translate button.</summary>
    public string TranslateHint => UiLanguage.Get("Translate offline");

    /// <summary>Tooltip of the refresh button (Windows).</summary>
    public string RefreshHint => UiLanguage.Get("Refresh Ollama models");

    /// <summary>The refresh button is only used on Windows, for Ollama.</summary>
    public bool ShowRefresh => OperatingSystem.IsWindows();

    /// <summary>False while the Ollama model list loads.</summary>
    public bool CanRefresh { get => canRefresh; private set => Set(ref canRefresh, value, nameof(CanRefresh)); }

    /// <summary>Text to translate as a test.</summary>
    public string TestText { get => testText; set => Set(ref testText, value ?? "", nameof(TestText)); }

    /// <summary>Translates the test text with the chosen model.</summary>
    public ICommand TranslateCommand { get; }

    /// <summary>The test translation.</summary>
    public string Result { get => result; private set => Set(ref result, value, nameof(Result)); }

    /// <summary>True while a model task runs (shows a spinner).</summary>
    public bool IsWorking { get => isWorking; private set => Set(ref isWorking, value, nameof(IsWorking)); }

    /// <summary>The controls are locked while a model task runs.</summary>
    public bool ControlsEnabled => !work.IsOfflineBusy;

    /// <summary>Offline models of all providers: installed ones and the ones the pair needs.</summary>
    public ObservableCollection<OfflineModelRow> Models { get; } = [];

    /// <summary>Shows all texts in the new app language.</summary>
    internal void Localize() => OnAllPropertiesChanged();

    /// <summary>Called after the language pair changed: new suggestions, then a new check.</summary>
    internal async Task PairChangedAsync()
    {
        Result = "";
        UpdateSuggestions();
        await RefreshAsync();
    }

    /// <summary>Fills the model choices for the language pair (not on Windows, where Ollama lists them).</summary>
    internal void UpdateSuggestions()
    {
#if !WINDOWS
        var pair = Pair;
        suggestions = offlineTranslation.Providers.Where(provider => provider.Supports(pair)).ToArray();
        var preferred = offlineTranslation.Preferred(pair);
        providerIndex = preferred != null ? Array.IndexOf(suggestions, preferred) : suggestions.Length == 0 ? -1 : 0;
        ProviderNames = suggestions.Select(provider => $"{provider.Name} · {UiLanguage.Get(provider.Profile)}").ToArray();
        ShowProviders = suggestions.Length > 0;
        OnPropertyChanged(nameof(ProviderIndex));
#endif
    }

    /// <summary>Checks the chosen model and updates the state, the buttons and the model list.</summary>
    internal async Task RefreshAsync()
    {
#if WINDOWS
        await RefreshOllamaAsync();
#else
        if (work.IsOfflineBusy) return;
        int current = ++revision;
        var pair = Pair;
        var provider = SelectedProvider;
        ShowDownload = ShowUseOffline = ShowTestRow = false;
        Status = UiLanguage.Get(provider == null ? "No offline model for this language pair" : "Checking offline models…");
        try
        {
            bool installed = provider != null && await provider.IsAvailableAsync(pair);
            if (current != revision) return;
            if (provider != null)
            {
                Status = installed ? $"{provider.Name} · {UiLanguage.Get("Ready offline")}"
                    : $"{provider.Name} · {string.Join(", ", provider.RequiredModels(pair).Select(provider.ModelName))}";
                ShowDownload = !installed;
                useOffline = offlineTranslation.Preferred(pair) == provider;
                OnPropertyChanged(nameof(UseOffline));
                ShowUseOffline = ShowTestRow = installed;
            }
            await RefreshModelsAsync(current);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (current == revision) Status = UiLanguage.Get("Could not check offline models.");
        }
#endif
    }

#if WINDOWS
    private void ShowOllamaSelection()
    {
        bool selected = ProviderIndex > 0;
        ShowTestRow = selected && Pair.SourceLanguage != Pair.TargetLanguage;
        Status = selected
            ? $"Ollama · {UiLanguage.Get("Ready offline")}"
            : UiLanguage.Get("Select a model to translate cards with Ollama.");
    }

    private async Task RefreshOllamaAsync()
    {
        if (work.IsOfflineBusy) return;
        int current = ++revision;
        ShowProviders = ShowTestRow = false;
        CanRefresh = false;
        Status = UiLanguage.Get(OllamaTranslator.IsInstalled ? "Starting Ollama…" : "Checking offline models…");
        try
        {
            string[] models = await OllamaTranslator.ListModelsStartingAsync();
            if (current != revision) return;
            if (models.Length == 0)
            {
                Status = UiLanguage.Get("Ollama has no local models.");
                return;
            }
            string saved = OllamaTranslator.SelectedModel;
            int index = Array.IndexOf(models, saved);
            providerIndex = index >= 0 ? index + 1 : saved.Length == 0 ? 0 : -1;
            ProviderNames = new[] { UiLanguage.Get("Off") }.Concat(models).ToArray();
            OnPropertyChanged(nameof(ProviderIndex));
            ShowProviders = true;
            ShowOllamaSelection();
            if (providerIndex < 0) Status = UiLanguage.Get("The selected Ollama model is unavailable.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (current == revision)
            {
                Status = UiLanguage.Get(OllamaTranslator.IsInstalled
                    ? "Ollama is installed but could not start. Open it once, then refresh."
                    : "Start Ollama and refresh the model list.");
            }
        }
        finally
        {
            if (current == revision) CanRefresh = true;
        }
    }
#endif

    private async Task RefreshModelsAsync(int current)
    {
        var rows = new List<OfflineModelRow>();
        foreach (var provider in offlineTranslation.Providers)
        {
            var required = provider.RequiredModels(Pair);
            var models = required.Concat(offlineLanguages.SelectMany(source => offlineLanguages.SelectMany(target =>
                provider.RequiredModels(new(source.Code, target.Code))))).Distinct(StringComparer.Ordinal);
            foreach (string model in models)
            {
                bool installed = await provider.IsInstalledAsync(model);
                if (!installed && !required.Contains(model)) continue;
                string label = $"{provider.ModelName(model)} · {provider.Name}";
                rows.Add(new OfflineModelRow($"{label}\n{UiLanguage.Get(installed ? "Installed" : "Not downloaded")}",
                    UiLanguage.Get(installed ? "Remove" : "Download"),
                    new RelayCommand(() => installed ? RemoveModelAsync(provider, model) : DownloadModelAsync(provider, model))));
            }
        }
        if (current != revision) return;
        Models.Clear();
        foreach (var row in rows) Models.Add(row);
    }

    private async Task DownloadRequiredModelsAsync()
    {
#if WINDOWS
        await RefreshOllamaAsync();
#else
        if (SelectedProvider is not { } provider) return;
        var pair = Pair;
        await RunAsync(async () =>
        {
            string[] required = provider.RequiredModels(pair);
            if (!await dialogs.ConfirmAsync(provider.Name, UiLanguage.Get("Download the required offline models?"),
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            foreach (string model in required)
            {
                Status = $"{UiLanguage.Get("Downloading offline model…")} · {provider.ModelName(model)}";
                await provider.DownloadAsync(model, DownloadProgress(provider, model));
            }
            if (!await provider.IsAvailableAsync(pair)) throw new InvalidOperationException("Offline model download was incomplete.");
            offlineTranslation.SetPreferred(pair, provider);
        });
#endif
    }

    private Task RemoveModelAsync(IOfflineModelProvider provider, string model) => RunAsync(async () =>
    {
        if (await dialogs.ConfirmAsync(provider.ModelName(model), UiLanguage.Get("Remove this downloaded package?"),
            UiLanguage.Get("Remove"), UiLanguage.Get("Cancel")))
            await provider.RemoveAsync(model);
    });

    private Task DownloadModelAsync(IOfflineModelProvider provider, string model) => RunAsync(async () =>
    {
        if (!await dialogs.ConfirmAsync(provider.ModelName(model), UiLanguage.Get("Download this offline model?"),
            UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
        Status = $"{UiLanguage.Get("Downloading offline model…")} · {provider.ModelName(model)}";
        await provider.DownloadAsync(model, DownloadProgress(provider, model));
        if (!await provider.IsInstalledAsync(model)) throw new InvalidOperationException("Offline model download was incomplete.");
    });

    /// <summary>Shows the download progress in the status line, for example "Downloading offline model… · Tiny Aya · 42%".</summary>
    private IProgress<double> DownloadProgress(IOfflineModelProvider provider, string model) =>
        new Progress<double>(value =>
            Status = $"{UiLanguage.Get("Downloading offline model…")} · {provider.ModelName(model)} · {value:P0}");

    private async Task TranslateTestTextAsync()
    {
        ILocalTranslator? provider = SelectedProvider;
#if WINDOWS
        if (ProviderIndex > 0) provider = new OllamaTranslator(OllamaTranslator.SelectedModel);
#endif
        if (provider == null || string.IsNullOrWhiteSpace(TestText)) return;
        var pair = Pair;
        string text = TestText.Trim();
        await RunAsync(async () =>
        {
            Result = "";
            Result = (await provider.TranslateAsync(new(text, pair))).Text;
        });
    }

    // Runs one model task: locks the controls, shows the spinner and reports errors.
    private async Task RunAsync(Func<Task> action)
    {
        if (work.IsBusy) return;
        work.IsOfflineBusy = true;
        revision++;
        IsWorking = true;
        try { await action(); }
        catch (TimeoutException)
        {
            await diagnostics.RecordAsync(DiagnosticEvent.OfflineModelDownloadTimedOut);
            await dialogs.ShowMessageAsync(Heading, UiLanguage.Get("Offline model download timed out. Try again."));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            await dialogs.ShowMessageAsync(Heading, UiLanguage.Get("Offline translation could not complete."));
        }
        finally
        {
            IsWorking = false;
            work.IsOfflineBusy = false;
            await RefreshAsync();
        }
    }

    private void Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
}
