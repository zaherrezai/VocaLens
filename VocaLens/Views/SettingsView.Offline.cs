using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Translation;

namespace VocaLens.Views;

public partial class SettingsView
{
    private readonly LanguageDefinition[] offlineLanguages = LanguageRegistry.Default.All
        .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationSource) ||
                           language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
    private IOfflineModelProvider[] offlineSuggestions = [];
    private bool updatingOffline;
    private bool offlineBusy;
    private int offlineRevision;

    private static LanguagePair OfflinePair => TranslationLanguages.Current;
    private IOfflineModelProvider? SelectedOfflineProvider =>
        OfflineProviders.SelectedIndex >= 0 && OfflineProviders.SelectedIndex < offlineSuggestions.Length
            ? offlineSuggestions[OfflineProviders.SelectedIndex] : null;

    private void InitializeOfflineTranslation()
    {
        LocalizeOfflineTranslation();
        UpdateOfflineSuggestions();
    }

    private void LocalizeOfflineTranslation()
    {
        UpdateSectionTitles();
        OfflineProviderLabel.Text = UiLanguage.Get("Suggested model");
        UseOfflineLabel.Text = UiLanguage.Get("Use offline translation for cards");
        OfflineText.Placeholder = UiLanguage.Get("Text to translate");
        var translate = UiLanguage.Get("Translate offline");
        SemanticProperties.SetDescription(TryOffline, translate);
        ToolTipProperties.SetText(TryOffline, translate);
#if WINDOWS
        var refresh = UiLanguage.Get("Refresh Ollama models");
        SemanticProperties.SetDescription(OfflineRefresh, refresh);
        ToolTipProperties.SetText(OfflineRefresh, refresh);
        OfflineRefresh.IsVisible = true;
#endif
    }

    private void UpdateOfflineSuggestions()
    {
#if WINDOWS
        OfflineProviderLabel.Text = UiLanguage.Get("Ollama model");
        return;
#else
        updatingOffline = true;
        var pair = OfflinePair;
        offlineSuggestions = OfflineTranslation.Providers.Where(provider => provider.Supports(pair)).ToArray();
        OfflineProviders.ItemsSource = offlineSuggestions.Select(provider => $"{provider.Name} · {UiLanguage.Get(provider.Profile)}").ToArray();
        OfflineProviderLabel.IsVisible = OfflineProviders.IsVisible = offlineSuggestions.Length > 1; // One choice needs no list
        var preferred = OfflineTranslation.Preferred(pair);
        OfflineProviders.SelectedIndex = preferred != null ? Array.IndexOf(offlineSuggestions, preferred)
            : offlineSuggestions.Length == 0 ? -1 : 0;
        updatingOffline = false;
#endif
    }

#if WINDOWS
    private void OfflineProviderChanged(object? sender, EventArgs e)
#else
    private async void OfflineProviderChanged(object? sender, EventArgs e)
#endif
    {
        if (updatingOffline) return;
        OfflineResult.Text = "";
#if WINDOWS
        if (OfflineProviders.SelectedIndex < 0) return;
        OllamaTranslator.SelectedModel = OfflineProviders.SelectedIndex == 0 ? "" : OfflineProviders.SelectedItem ?? "";
        ShowOllamaSelection();
#else
        await RefreshOfflineAsync();
#endif
    }

#if WINDOWS
    private void ShowOllamaSelection()
    {
        bool selected = OfflineProviders.SelectedIndex > 0;
        bool canTranslate = selected && OfflinePair.SourceLanguage != OfflinePair.TargetLanguage;
        OfflineTestRow.IsVisible = canTranslate;
        OfflineStatus.Text = selected
            ? $"Ollama · {UiLanguage.Get("Ready offline")}"
            : UiLanguage.Get("Select a model to translate cards with Ollama.");
    }

    private async Task RefreshOllamaAsync()
    {
        if (offlineBusy) return;
        int revision = ++offlineRevision;
        OfflineProviders.IsVisible = OfflineTestRow.IsVisible = GetOllama.IsVisible = false;
        OfflineRefresh.IsEnabled = false;
        OfflineStatus.Text = UiLanguage.Get(OllamaTranslator.IsInstalled ? "Starting Ollama…" : "Checking offline models…");
        try
        {
            string[] models = await OllamaTranslator.ListModelsStartingAsync();
            if (revision != offlineRevision) return;
            if (models.Length == 0)
            {
                OfflineStatus.Text = UiLanguage.Get("Ollama has no local models.");
                return;
            }
            updatingOffline = true;
            try
            {
                OfflineProviders.ItemsSource = new[] { UiLanguage.Get("Off") }.Concat(models).ToArray();
                string saved = OllamaTranslator.SelectedModel;
                int index = Array.IndexOf(models, saved);
                OfflineProviders.SelectedIndex = index >= 0 ? index + 1 : saved.Length == 0 ? 0 : -1;
                OfflineProviderLabel.IsVisible = OfflineProviders.IsVisible = true;
            }
            finally { updatingOffline = false; }
            ShowOllamaSelection();
            if (OfflineProviders.SelectedIndex < 0)
                OfflineStatus.Text = UiLanguage.Get("The selected Ollama model is unavailable.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (revision == offlineRevision)
            {
                bool installed = OllamaTranslator.IsInstalled;
                OfflineStatus.Text = UiLanguage.Get(installed ? "Ollama is installed but could not start. Open it once, then refresh."
                    : "Runs on this computer. Install Ollama, download a model in it, then refresh.");
                GetOllama.IsVisible = !installed;
            }
        }
        finally
        {
            if (revision == offlineRevision) OfflineRefresh.IsEnabled = true;
        }
    }
#endif

    private async Task RefreshOfflineAsync()
    {
#if WINDOWS
        await RefreshOllamaAsync();
#else
        if (offlineBusy) return;
        int revision = ++offlineRevision;
        var pair = OfflinePair;
        var provider = SelectedOfflineProvider;
        DownloadOffline.IsVisible = UseOffline.IsVisible = UseOfflineLabel.IsVisible = OfflineTestRow.IsVisible = false;
        OfflineStatus.Text = UiLanguage.Get(provider == null ? "No offline model for this language pair" : "Checking offline models…");
        try
        {
            bool installed = provider != null && await provider.IsAvailableAsync(pair);
            if (revision != offlineRevision) return;
            if (provider != null)
            {
                OfflineStatus.Text = installed ? $"{provider.Name} · {UiLanguage.Get("Ready offline")}"
                    : UiLanguage.Get("Download the languages below to translate without internet.");
                DownloadOffline.Text = UiLanguage.Get("Download");
                DownloadOffline.IsVisible = false; // Each language model has its own Download button below
                updatingOffline = true;
                UseOffline.IsToggled = OfflineTranslation.Preferred(pair) == provider;
                updatingOffline = false;
                UseOffline.IsVisible = UseOfflineLabel.IsVisible = OfflineTestRow.IsVisible = installed;
            }
            await RefreshOfflinePackagesAsync(revision);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (revision == offlineRevision) OfflineStatus.Text = UiLanguage.Get("Could not check offline models.");
        }
#endif
    }

    private async Task RefreshOfflinePackagesAsync(int revision)
    {
        var rows = new List<View>();
        foreach (var provider in OfflineTranslation.Providers)
        {
            var required = provider.RequiredModels(OfflinePair);
            var models = required.Concat(offlineLanguages.SelectMany(source => offlineLanguages.SelectMany(target =>
                provider.RequiredModels(new(source.Code, target.Code))))).Distinct(StringComparer.Ordinal);
            foreach (string model in models)
            {
                // One row per language model: the ones this language pair needs, plus any other downloaded ones.
                bool installed = await provider.IsInstalledAsync(model);
                if (!installed && !required.Contains(model)) continue;
                string detail = installed ? $"{UiLanguage.Get("Installed")} · {provider.Name}"
                    : $"{UiLanguage.Get("Not downloaded")} · {UiLanguage.Get("About 30 MB per language. Works without internet.")}";
                rows.Add(PackageRow(provider.ModelName(model), detail, UiLanguage.Get(installed ? "Remove" : "Download"), !installed,
                    installed ? async () => await RemoveOfflineModelAsync(provider, model) : async () => await DownloadOfflineModelAsync(provider, model)));
            }
        }
        if (revision != offlineRevision) return;
        OfflinePackages.Clear();
        foreach (var row in rows) OfflinePackages.Add(row);
    }

    private void UseOfflineChanged(object? sender, ToggledEventArgs e)
    {
        if (!updatingOffline && SelectedOfflineProvider is { } provider)
            OfflineTranslation.SetPreferred(OfflinePair, e.Value ? provider : null);
    }

    private async void DownloadOfflineModels(object? sender, EventArgs e)
    {
#if WINDOWS
        await RefreshOllamaAsync();
#else
        if (SelectedOfflineProvider is not { } provider) return;
        var pair = OfflinePair;
        await RunOfflineOperationAsync(async () =>
        {
            string[] required = provider.RequiredModels(pair);
            if (!await DisplayAlertAsync(provider.Name, UiLanguage.Get("Download the required offline models?"),
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            foreach (string model in required)
            {
                OfflineStatus.Text = $"{UiLanguage.Get("Downloading offline model…")} · {provider.ModelName(model)}";
                await provider.DownloadAsync(model);
            }
            if (!await provider.IsAvailableAsync(pair)) throw new InvalidOperationException("Offline model download was incomplete.");
            OfflineTranslation.SetPreferred(pair, provider);
        });
#endif
    }

    private async Task RemoveOfflineModelAsync(IOfflineModelProvider provider, string model)
    {
        await RunOfflineOperationAsync(async () =>
        {
            if (await DisplayAlertAsync(provider.ModelName(model), UiLanguage.Get("Remove this downloaded package?"),
                UiLanguage.Get("Remove"), UiLanguage.Get("Cancel")))
                await provider.RemoveAsync(model);
        });
    }

    private async Task DownloadOfflineModelAsync(IOfflineModelProvider provider, string model)
    {
        await RunOfflineOperationAsync(async () =>
        {
            if (!await DisplayAlertAsync(provider.ModelName(model), UiLanguage.Get("Download this offline model?"),
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            OfflineStatus.Text = $"{UiLanguage.Get("Downloading offline model…")} · {provider.ModelName(model)}";
            await provider.DownloadAsync(model);
            if (!await provider.IsInstalledAsync(model)) throw new InvalidOperationException("Offline model download was incomplete.");
        });
    }

    private async void TranslateOfflineText(object? sender, EventArgs e)
    {
        ILocalTranslator? provider = SelectedOfflineProvider;
#if WINDOWS
        if (OfflineProviders.SelectedIndex > 0)
            provider = new OllamaTranslator(OllamaTranslator.SelectedModel);
#endif
        if (provider == null ||
            string.IsNullOrWhiteSpace(OfflineText.Text)) return;
        var pair = OfflinePair;
        string text = OfflineText.Text.Trim();
        await RunOfflineOperationAsync(async () =>
        {
            OfflineResult.Text = "";
            OfflineResult.Text = (await provider.TranslateAsync(new(text, pair))).Text;
        });
    }

    private async Task RunOfflineOperationAsync(Func<Task> action)
    {
        if (offlineBusy || managingPackage) return;
        offlineBusy = true;
        offlineRevision++;
        OfflineControls.IsEnabled = false;
        Source.IsEnabled = Target.IsEnabled = false;
        OfflineProgress.IsVisible = OfflineProgress.IsRunning = true;
        try { await action(); }
        catch (TimeoutException)
        {
            await AppDiagnostics.RecordAsync(DiagnosticEvent.OfflineModelDownloadTimedOut);
            await DisplayAlertAsync(OfflineHeading.Text, UiLanguage.Get("Offline model download timed out. Try again."), "OK");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            await DisplayAlertAsync(OfflineHeading.Text, UiLanguage.Get("Offline translation could not complete."), "OK");
        }
        finally
        {
            OfflineProgress.IsVisible = OfflineProgress.IsRunning = false;
            OfflineControls.IsEnabled = true;
            Source.IsEnabled = Target.IsEnabled = true;
            offlineBusy = false;
            await RefreshOfflineAsync();
        }
    }
}
