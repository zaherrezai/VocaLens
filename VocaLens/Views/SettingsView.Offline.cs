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

    private LanguagePair? OfflinePair => OfflineSource.SelectedIndex < 0 || OfflineTarget.SelectedIndex < 0
        ? null : new(offlineLanguages[OfflineSource.SelectedIndex].Code, offlineLanguages[OfflineTarget.SelectedIndex].Code);
    private IOfflineModelProvider? SelectedOfflineProvider =>
        OfflineProviders.SelectedIndex >= 0 && OfflineProviders.SelectedIndex < offlineSuggestions.Length
            ? offlineSuggestions[OfflineProviders.SelectedIndex] : null;

    private void InitializeOfflineTranslation()
    {
        updatingOffline = true;
        OfflineSource.ItemsSource = OfflineTarget.ItemsSource = offlineLanguages.Select(language => language.Name).ToArray();
        OfflineSource.SelectedIndex = Array.FindIndex(offlineLanguages, language => language.Code == ScanLanguages.Current.Code);
        OfflineTarget.SelectedIndex = Array.FindIndex(offlineLanguages, language =>
            language.Code == Preferences.Default.Get("translation.language", "fa"));
        updatingOffline = false;
        LocalizeOfflineTranslation();
        UpdateOfflineSuggestions();
    }

    private void LocalizeOfflineTranslation()
    {
        OfflineHeading.Text = UiLanguage.Get("Offline translation");
        OfflineSourceLabel.Text = OfflineSource.Title = UiLanguage.Get("Source language");
        OfflineTargetLabel.Text = OfflineTarget.Title = UiLanguage.Get("Target language");
        OfflineProviderLabel.Text = OfflineProviders.Title = UiLanguage.Get("Suggested model");
        UseOfflineLabel.Text = UiLanguage.Get("Use offline translation for cards");
        OfflineText.Placeholder = UiLanguage.Get("Text to translate");
        TryOffline.Text = UiLanguage.Get("Translate offline");
    }

    private void UpdateOfflineSuggestions()
    {
        updatingOffline = true;
        var pair = OfflinePair;
        offlineSuggestions = pair == null ? [] : OfflineTranslation.Providers.Where(provider => provider.Supports(pair)).ToArray();
        OfflineProviders.ItemsSource = offlineSuggestions.Select(provider => provider.Name).ToArray();
        OfflineProviderLabel.IsVisible = OfflineProviders.IsVisible = offlineSuggestions.Length > 0;
        var preferred = pair == null ? null : OfflineTranslation.Preferred(pair);
        OfflineProviders.SelectedIndex = preferred != null ? Array.IndexOf(offlineSuggestions, preferred)
            : offlineSuggestions.Length == 0 ? -1 : 0;
        updatingOffline = false;
    }

    private async void OfflinePairChanged(object? sender, EventArgs e)
    {
        if (updatingOffline) return;
        OfflineResult.Text = "";
        UpdateOfflineSuggestions();
        await RefreshOfflineAsync();
    }

    private async void OfflineProviderChanged(object? sender, EventArgs e)
    {
        if (updatingOffline) return;
        OfflineResult.Text = "";
        await RefreshOfflineAsync();
    }

    private async Task RefreshOfflineAsync()
    {
        if (offlineBusy) return;
        int revision = ++offlineRevision;
        var pair = OfflinePair;
        var provider = SelectedOfflineProvider;
        DownloadOffline.IsVisible = UseOffline.IsVisible = UseOfflineLabel.IsVisible = OfflineText.IsVisible = TryOffline.IsVisible = false;
        OfflineStatus.Text = UiLanguage.Get(provider == null ? "No offline model for this language pair" : "Checking offline models…");
        try
        {
            bool installed = pair != null && provider != null && await provider.IsAvailableAsync(pair);
            if (revision != offlineRevision) return;
            if (pair != null && provider != null)
            {
                OfflineStatus.Text = installed ? $"{provider.Name} · {UiLanguage.Get("Ready offline")}"
                    : $"{provider.Name} · {string.Join(", ", provider.RequiredModels(pair).Select(provider.ModelName))}";
                DownloadOffline.Text = UiLanguage.Get("Download offline models");
                DownloadOffline.IsVisible = !installed;
                updatingOffline = true;
                UseOffline.IsToggled = OfflineTranslation.Preferred(pair) == provider;
                updatingOffline = false;
                UseOffline.IsVisible = UseOfflineLabel.IsVisible = OfflineText.IsVisible = TryOffline.IsVisible = installed;
            }
            await RefreshOfflinePackagesAsync(revision);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (revision == offlineRevision) OfflineStatus.Text = UiLanguage.Get("Could not check offline models.");
        }
    }

    private async Task RefreshOfflinePackagesAsync(int revision)
    {
        var rows = new List<View>();
        foreach (var provider in OfflineTranslation.Providers)
        {
            var models = offlineLanguages.SelectMany(source => offlineLanguages.SelectMany(target =>
                provider.RequiredModels(new(source.Code, target.Code)))).Distinct(StringComparer.Ordinal);
            foreach (string model in models)
            {
                if (!await provider.IsInstalledAsync(model)) continue;
                var button = new Button { Text = $"{UiLanguage.Get("Remove")} · {provider.Name} · {provider.ModelName(model)}" };
                button.Clicked += async (_, _) => await RemoveOfflineModelAsync(provider, model);
                rows.Add(button);
            }
        }
        if (revision != offlineRevision) return;
        OfflinePackages.Clear();
        foreach (var row in rows) OfflinePackages.Add(row);
    }

    private void UseOfflineChanged(object? sender, ToggledEventArgs e)
    {
        if (!updatingOffline && OfflinePair is { } pair && SelectedOfflineProvider is { } provider)
            OfflineTranslation.SetPreferred(pair, e.Value ? provider : null);
    }

    private async void DownloadOfflineModels(object? sender, EventArgs e)
    {
        if (OfflinePair is not { } pair || SelectedOfflineProvider is not { } provider) return;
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

    private async void TranslateOfflineText(object? sender, EventArgs e)
    {
        if (OfflinePair is not { } pair || SelectedOfflineProvider is not { } provider ||
            string.IsNullOrWhiteSpace(OfflineText.Text)) return;
        string text = OfflineText.Text.Trim();
        await RunOfflineOperationAsync(async () =>
        {
            OfflineResult.Text = "";
            OfflineResult.Text = (await provider.TranslateAsync(new(text, pair))).Text;
        });
    }

    private async Task RunOfflineOperationAsync(Func<Task> action)
    {
        if (offlineBusy) return;
        offlineBusy = true;
        offlineRevision++;
        OfflineControls.IsEnabled = false;
        OfflineProgress.IsVisible = OfflineProgress.IsRunning = true;
        try { await action(); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            await DisplayAlertAsync(OfflineHeading.Text, UiLanguage.Get("Offline translation could not complete."), "OK");
        }
        finally
        {
            OfflineProgress.IsVisible = OfflineProgress.IsRunning = false;
            OfflineControls.IsEnabled = true;
            offlineBusy = false;
            await RefreshOfflineAsync();
        }
    }
}
