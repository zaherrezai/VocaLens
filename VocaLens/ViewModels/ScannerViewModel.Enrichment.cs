using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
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

        AiSettings settings = ReadSettings();
        ProviderSettings? provider = GetProviderSettings(settings);
        if (provider == null)
        {
            return;
        }

        IsEnriching = true;
        _cancelledByUser = false;
        try
        {
            _geminiCancellation = new CancellationTokenSource();
            string responseText = await SendWithRetry(provider, _geminiCancellation.Token);

            string json = SelectedProvider == "Google Gemini"
                ? ReadGeminiText(responseText)
                : ReadOpenAiText(responseText);
            MergeGeminiResponse(json, CardDrafts);
            OnPropertyChanged(nameof(CardsJson));
            GeminiResultJson = json;
            ProviderStatus = $"{CardDrafts.Count} cards updated with {SelectedProvider}.";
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

    private async Task<string> SendWithRetry(ProviderSettings provider, CancellationToken cancellationToken) // Sends with limited retries
    {
        if (SelectedProvider == "Google Gemini")
            return await SendGeminiBackground(provider, cancellationToken);

        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        int attempts = maxRetries + 1;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            ProviderStatus = $"{SelectedProvider}: attempt {attempt} of {attempts}...";
            using var request = SelectedProvider == "Google Gemini"
                ? BuildGeminiRequest(provider)
                : BuildOpenAiRequest(provider, SelectedProvider == "Custom");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                using HttpResponseMessage response = await GeminiClient.SendAsync(request, timeout.Token);
                string responseText = await response.Content.ReadAsStringAsync(timeout.Token);
                bool retryable = IsRetryable(response.StatusCode);
                if (response.IsSuccessStatusCode) return responseText;
                if (!retryable || attempt == attempts)
                    throw new InvalidOperationException(
                        $"{SelectedProvider} request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < attempts)
            {
            }

            if (attempt < attempts)
            {
                int delaySeconds = attempt * 2;
                ProviderStatus = $"{SelectedProvider}: retrying in {delaySeconds} seconds...";
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);
            }
        }
        throw new TimeoutException("Provider request did not complete.");
    }

    private async Task<string> SendGeminiBackground(ProviderSettings provider, CancellationToken cancellationToken) // Polls one Gemini interaction
    {
        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        using var overall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overall.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        string? interactionId = null;
        string responseText = string.Empty;

        for (int attempt = 1; attempt <= maxRetries + 1; attempt++)
        {
            ProviderStatus = $"Google Gemini: starting interaction ({attempt}/{maxRetries + 1})...";
            using var request = BuildGeminiRequest(provider);
            using HttpResponseMessage response = await GeminiClient.SendAsync(request, overall.Token);
            responseText = await response.Content.ReadAsStringAsync(overall.Token);
            if (response.IsSuccessStatusCode) break;
            bool retryable = IsRetryable(response.StatusCode);
            if (!retryable || attempt > maxRetries)
                throw new InvalidOperationException($"Google Gemini request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            int delay = attempt * 2;
            ProviderStatus = $"Google Gemini: service busy, retrying in {delay} seconds...";
            await Task.Delay(TimeSpan.FromSeconds(delay), overall.Token);
        }

        string status = ReadInteractionState(responseText, out interactionId);
        if (status == "completed") return responseText;
        if (string.IsNullOrWhiteSpace(interactionId)) throw new InvalidOperationException("Gemini did not return an interaction ID.");

        int pollFailures = 0;
        while (!overall.IsCancellationRequested)
        {
            ProviderStatus = $"Google Gemini: {status}, waiting for completion...";
            await Task.Delay(TimeSpan.FromSeconds(3), overall.Token);
            using var poll = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://generativelanguage.googleapis.com/v1beta/interactions/{Uri.EscapeDataString(interactionId)}");
            poll.Headers.Add("x-goog-api-key", provider.ApiKey);
            using HttpResponseMessage response = await GeminiClient.SendAsync(poll, overall.Token);
            responseText = await response.Content.ReadAsStringAsync(overall.Token);
            if (!response.IsSuccessStatusCode)
            {
                bool retryable = IsRetryable(response.StatusCode);
                if (retryable && pollFailures++ < maxRetries) continue;
                throw new InvalidOperationException($"Gemini status check failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            }
            pollFailures = 0;
            status = ReadInteractionState(responseText, out _);
            if (status == "completed") return responseText;
            if (status == "failed") throw new InvalidOperationException($"Gemini interaction failed: {ReadSafeError(responseText)}");
        }
        throw new OperationCanceledException(overall.Token);
    }

    private static string ReadInteractionState(string responseJson, out string? id) // Reads interaction progress
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        id = document.RootElement.TryGetProperty("id", out JsonElement idElement) ? idElement.GetString() : null;
        return document.RootElement.TryGetProperty("status", out JsonElement statusElement)
            ? statusElement.GetString() ?? "unknown"
            : "unknown";
    }

    private static int GetTimeoutSeconds(ProviderSettings provider) // Limits request timeout
    {
        return Math.Clamp(provider.TimeoutSeconds ?? 300, 30, 300);
    }

    private static int GetMaxRetries(ProviderSettings provider) // Limits retry count
    {
        return Math.Clamp(provider.MaxRetries ?? 2, 0, 3);
    }

    private static bool IsRetryable(System.Net.HttpStatusCode statusCode) // Checks transient failures
    {
        return statusCode is System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.ServiceUnavailable;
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

    private ProviderSettings? GetProviderSettings(AiSettings settings) // Validates provider settings
    {
        var provider = ProviderFor(settings);
        provider.Model = Preferences.Default.Get($"ai.model.{SelectedProvider}", provider.Model ?? string.Empty);
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            ProviderStatus = $"Add an API key for {SelectedProvider} to gemini.local.json.";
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

    private HttpRequestMessage BuildGeminiRequest(ProviderSettings provider) // Builds one Gemini request
    {
        var input = new
        {
            sourceLanguage = "de",
            targetLanguage = "fa",
            context = string.IsNullOrWhiteSpace(ExtractedText) ? null : ExtractedText,
            cards = CardDrafts.Select(card => new { card.Id, card.OriginalText, card.CardType })
        };
        string prompt = BuildPrompt(input);
        var body = new
        {
            model = NormalizeGeminiModel(provider.Model),
            input = prompt,
            background = true,
            response_format = new
            {
                type = "text",
                mime_type = "application/json",
                schema = GeminiSchema()
            }
        };
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://generativelanguage.googleapis.com/v1beta/interactions");
        request.Headers.Add("x-goog-api-key", provider.ApiKey);
        request.Content = JsonContent.Create(body, options: JsonOptions());
        return request;
    }

    private static string NormalizeGeminiModel(string? model) // Updates retired Gemini models
    {
        return string.IsNullOrWhiteSpace(model) || model.Equals("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase)
            ? "gemini-3.8-flash"
            : model.Trim();
    }

    private HttpRequestMessage BuildOpenAiRequest(ProviderSettings provider, bool custom) // Builds an OpenAI request
    {
        var input = new
        {
            sourceLanguage = "de",
            targetLanguage = "fa",
            context = string.IsNullOrWhiteSpace(ExtractedText) ? null : ExtractedText,
            cards = CardDrafts.Select(card => new { card.Id, card.OriginalText, card.CardType })
        };
        var body = new
        {
            model = provider.Model,
            input = BuildPrompt(input),
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "vocalens_cards",
                    strict = true,
                    schema = GeminiSchema()
                }
            }
        };
        string url = custom ? provider.BaseUrl! : "https://api.openai.com/v1/responses";
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provider.ApiKey);
        request.Content = JsonContent.Create(body, options: JsonOptions());
        return request;
    }

}
