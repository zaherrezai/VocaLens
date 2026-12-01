using VocaLens.Services;
using System.Text.Json;
using static VocaLens.ViewModels.CardResponse;

namespace VocaLens.ViewModels;

internal partial class ScannerViewModel
{
    internal async Task<string> CompleteCardDetailsAsync(CardDraft card)
    {
        if (IsEnriching) return UiLanguage.Get("Another card request is running");
        IsEnriching = true;
        try
        {
            string? reason = await TryEnrichOnlineAsync([card], card.SourceLanguage, card.TranslationLanguage,
                "", CancellationToken.None);
            if (reason != null) return reason;
            SaveLibrary();
            return UiLanguage.Get(card.HasLearningDetails ? "Card details updated" : "No additional details were returned");
        }
        finally { IsEnriching = false; }
    }

    private async Task<string?> TryEnrichOnlineAsync(CardDraft[] batch, string source, string target,
        string context, CancellationToken cancellationToken)
    {
        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            return UiLanguage.Get("No internet connection");
        try
        {
            AiSettings settings = ReadSettings();
            var providerName = SelectedProvider;
            var (provider, reason) = await GetProviderSettings(settings);
            if (provider == null) return reason;

            var prompt = CardProviderClient.CreatePrompt(context, batch, source, target);
            var client = new CardProviderClient(providerName, prompt, batch.Select(card => card.Id).ToArray(), status => ProviderStatus = status);
            using var onlineBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            onlineBudget.CancelAfter(TimeSpan.FromSeconds(30));
            string responseText = await client.SendAsync(provider, onlineBudget.Token);
            cancellationToken.ThrowIfCancellationRequested();

            string json = providerName == "Google Gemini"
                ? ReadGeminiText(responseText)
                : ReadOpenAiText(responseText);
            MergeCards(json, batch, providerName);
            foreach (var card in batch) card.TranslationLanguage = target;
            GeminiResultJson = json;
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UiLanguage.Get("Online request timed out");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            return UiLanguage.Get("Online request failed");
        }
    }

    private void CancelGemini() // Cancels the Gemini request
    {
        if (!IsEnriching) return;
        _geminiCancellation?.Cancel();
    }

    private static AiSettings ReadSettings() // Reads local provider settings
    {
        string[] paths =
        {
            Path.Combine(AppContext.BaseDirectory, "gemini.local.json"),
            Path.Combine(Environment.CurrentDirectory, "gemini.local.json"),
            Path.Combine(FileSystem.AppDataDirectory, "gemini.local.json")
        };
        foreach (string path in paths.Distinct())
        {
            if (!File.Exists(path)) continue;
            try
            {
                AiSettings? settings = JsonSerializer.Deserialize<AiSettings>(File.ReadAllText(path), JsonOptions());
                if (settings != null)
                {
                    if (!string.IsNullOrWhiteSpace(settings.ApiKey) && string.IsNullOrWhiteSpace(settings.Gemini.ApiKey))
                        settings.Gemini.ApiKey = settings.ApiKey;
                    return settings;
                }
            }
            catch (JsonException)
            {
                return new AiSettings();
            }
        }

        var result = new AiSettings();
        result.Gemini.ApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY");
        result.OpenAI.ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        return result;
    }

    public string SelectedModel
    {
        get => Preferences.Default.Get($"ai.model.{SelectedProvider}", ProviderFor(ReadSettings()).Model ?? string.Empty);
        set
        {
            if (IsEnriching) return;
            string key = $"ai.model.{SelectedProvider}";
            if (string.IsNullOrWhiteSpace(value)) Preferences.Default.Remove(key);
            else Preferences.Default.Set(key, value.Trim());
        }
    }

    private ProviderSettings ProviderFor(AiSettings settings) // Finds provider configuration
    {
        return SelectedProvider switch
        {
            "Google Gemini" => settings.Gemini,
            "OpenAI" => settings.OpenAI,
            _ => settings.Custom
        };
    }

    private async Task<(ProviderSettings? Provider, string Reason)> GetProviderSettings(AiSettings settings)
    {
        var provider = ProviderFor(settings);
        provider.Model = Preferences.Default.Get($"ai.model.{SelectedProvider}", provider.Model ?? string.Empty);
        try
        {
            var saved = await SecureStorage.Default.GetAsync("provider.key." + SelectedProvider);
            if (!string.IsNullOrWhiteSpace(saved)) provider.ApiKey = saved;
        }
        catch (Exception)
        {
        }
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            return (null, UiLanguage.Get("No online API key"));
        }
        if (string.IsNullOrWhiteSpace(provider.Model))
        {
            return (null, UiLanguage.Get("Online model is not configured"));
        }
        if (SelectedProvider == "Custom" && !Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out _))
        {
            return (null, UiLanguage.Get("Online model is not configured"));
        }
        return (provider, "");
    }
}
