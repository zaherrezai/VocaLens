using VocaLens.Services;
using System.Text.Json;
using static VocaLens.ViewModels.CardResponse;

namespace VocaLens.ViewModels;

internal partial class ScannerViewModel
{
    private async Task EnrichCards() // Fills cards with Gemini
    {
        if (IsEnriching) return;
        if (CardDrafts.Count == 0)
        {
            ProviderStatus = "Create cards before enrichment.";
            return;
        }

        var batch = CardDrafts.ToArray();
        var context = ExtractedText;
        var source = scanLanguage;
        IsEnriching = true;
        _cancelledByUser = false;
        try
        {
            _geminiCancellation = new CancellationTokenSource();
            AiSettings settings = ReadSettings();
            var providerName = SelectedProvider;
            var provider = await GetProviderSettings(settings);
            if (provider == null) return;

            var target = Preferences.Default.Get("translation.language", "fa");
            var prompt = CardProviderClient.CreatePrompt(context, batch, source, target);
            var client = new CardProviderClient(providerName, prompt, batch.Select(card => card.Id).ToArray(), status => ProviderStatus = status);
            string responseText = await client.SendAsync(provider, _geminiCancellation.Token);

            string json = providerName == "Google Gemini"
                ? ReadGeminiText(responseText)
                : ReadOpenAiText(responseText);
            MergeCards(json, batch, providerName);
            foreach (var card in batch) card.TranslationLanguage = target;
            OnPropertyChanged(nameof(CardsJson));
            GeminiResultJson = json;
            ProviderStatus = $"{batch.Length} cards updated with {providerName}.";
            foreach (var item in SelectionBasket) item.CreatedHere = false;
            SaveLibrary();
            AreCardsVisible = true;
        }
        catch (OperationCanceledException)
        {
            ProviderStatus = _cancelledByUser ? "Request cancelled." : "Provider request timed out after all attempts.";
        }
        catch (Exception exception)
        {
            ProviderStatus = exception.Message;
        }
        finally
        {
            _geminiCancellation?.Dispose();
            _geminiCancellation = null;
            IsEnriching = false;
        }
    }

    private void CancelGemini() // Cancels the Gemini request
    {
        if (!IsEnriching) return;
        _cancelledByUser = true;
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

    private async Task<ProviderSettings?> GetProviderSettings(AiSettings settings) // Validates provider settings
    {
        var provider = ProviderFor(settings);
        provider.Model = Preferences.Default.Get($"ai.model.{SelectedProvider}", provider.Model ?? string.Empty);
        try
        {
            var saved = await SecureStorage.Default.GetAsync("provider.key." + SelectedProvider);
            if (!string.IsNullOrWhiteSpace(saved)) provider.ApiKey = saved;
        }
        catch (Exception) when (!string.IsNullOrWhiteSpace(provider.ApiKey))
        {
        }
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            ProviderStatus = $"Add an API key for {SelectedProvider} in Settings.";
            return null;
        }
        if (string.IsNullOrWhiteSpace(provider.Model))
        {
            ProviderStatus = $"Choose a model for {SelectedProvider} in Settings.";
            return null;
        }
        if (SelectedProvider == "Custom" && !Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out _))
        {
            ProviderStatus = "Add a valid Custom baseUrl to gemini.local.json.";
            return null;
        }
        return provider;
    }
}
