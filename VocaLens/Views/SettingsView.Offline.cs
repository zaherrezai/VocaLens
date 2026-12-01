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
        OfflineHeading.Text = UiLanguage.Get("Offline models");
        OfflineProviderLabel.Text = OfflineProviders.Title = UiLanguage.Get("Suggested model");
        UseOfflineLabel.Text = UiLanguage.Get("Use offline translation for cards");
        OfflineText.Placeholder = UiLanguage.Get("Text to translate");
        TryOffline.Text = UiLanguage.Get("Translate offline");
    }

    private void UpdateOfflineSuggestions()
    {
        updatingOffline = true;
        var pair = OfflinePair;
        offlineSuggestions = OfflineTranslation.Providers.Where(provider => provider.Supports(pair)).ToArray();
        OfflineProviders.ItemsSource = offlineSuggestions.Select(provider => $"{provider.Name} · {UiLanguage.Get(provider.Profile)}").ToArray();
        OfflineProviderLabel.IsVisible = OfflineProviders.IsVisible = offlineSuggestions.Length > 0;
        var preferred = OfflineTranslation.Preferred(pair);
        OfflineProviders.SelectedIndex = preferred != null ? Array.IndexOf(offlineSuggestions, preferred)
            : offlineSuggestions.Length == 0 ? -1 : 0;
        updatingOffline = false;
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
            bool installed = provider != null && await provider.IsAvailableAsync(pair);
            if (revision != offlineRevision) return;
            if (provider != null)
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
            var required = provider.RequiredModels(OfflinePair);
            var models = required.Concat(offlineLanguages.SelectMany(source => offlineLanguages.SelectMany(target =>
                provider.RequiredModels(new(source.Code, target.Code))))).Distinct(StringComparer.Ordinal);
            foreach (string model in models)
            {
                bool installed = await provider.IsInstalledAsync(model);
                if (!installed && !required.Contains(model)) continue;
                string label = $"{provider.ModelName(model)} · {provider.Name}";
                var button = new Button { Text = UiLanguage.Get(installed ? "Remove" : "Download") };
                SemanticProperties.SetDescription(button, $"{button.Text} · {label}");
                button.Clicked += async (_, _) =>
                {
                    if (installed) await RemoveOfflineModelAsync(provider, model);
                    else await DownloadOfflineModelAsync(provider, model);
                };
                var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                    ColumnSpacing = 8 };
                row.Add(new Label { Text = $"{label}\n{UiLanguage.Get(installed ? "Installed" : "Not downloaded")}",
                    VerticalOptions = LayoutOptions.Center });
                row.Add(button, 1);
                rows.Add(row);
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
        if (SelectedOfflineProvider is not { } provider ||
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
