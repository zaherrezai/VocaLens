using System.Net.Http.Json;
using System.Text.Json;
using VocaLens.ViewModels;
using static VocaLens.ViewModels.CardResponse;

namespace VocaLens.Services;

internal sealed class CardProviderClient(string providerName, string prompt, Action<string> report)
{
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static string CreatePrompt(string context, IEnumerable<CardDraft> cards) // Captures the request content
    {
        var input = new
        {
            sourceLanguage = "de",
            targetLanguage = "fa",
            context = string.IsNullOrWhiteSpace(context) ? null : context,
            cards = cards.Select(card => new { card.Id, card.OriginalText, card.CardType })
        };
        return BuildPrompt(input);
    }

    internal async Task<string> SendAsync(ProviderSettings provider, CancellationToken cancellationToken) // Sends with limited retries
    {
        if (providerName == "Google Gemini")
            return await SendGeminiBackground(provider, cancellationToken);

        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        int attempts = maxRetries + 1;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            report($"{providerName}: attempt {attempt} of {attempts}...");
            using var request = BuildOpenAiRequest(provider, providerName == "Custom");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                using HttpResponseMessage response = await Client.SendAsync(request, timeout.Token);
                string responseText = await response.Content.ReadAsStringAsync(timeout.Token);
                bool retryable = IsRetryable(response.StatusCode);
                if (response.IsSuccessStatusCode) return responseText;
                if (!retryable || attempt == attempts)
                    throw new InvalidOperationException(
                        $"{providerName} request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < attempts)
            {
            }

            if (attempt < attempts)
            {
                int delaySeconds = attempt * 2;
                report($"{providerName}: retrying in {delaySeconds} seconds...");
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
            report($"Google Gemini: starting interaction ({attempt}/{maxRetries + 1})...");
            using var request = BuildGeminiRequest(provider);
            using HttpResponseMessage response = await Client.SendAsync(request, overall.Token);
            responseText = await response.Content.ReadAsStringAsync(overall.Token);
            if (response.IsSuccessStatusCode) break;
            bool retryable = IsRetryable(response.StatusCode);
            if (!retryable || attempt > maxRetries)
                throw new InvalidOperationException($"Google Gemini request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            int delay = attempt * 2;
            report($"Google Gemini: service busy, retrying in {delay} seconds...");
            await Task.Delay(TimeSpan.FromSeconds(delay), overall.Token);
        }

        string status = ReadInteractionState(responseText, out interactionId);
        if (status == "completed") return responseText;
        if (string.IsNullOrWhiteSpace(interactionId)) throw new InvalidOperationException("Gemini did not return an interaction ID.");

        int pollFailures = 0;
        while (!overall.IsCancellationRequested)
        {
            report($"Google Gemini: {status}, waiting for completion...");
            await Task.Delay(TimeSpan.FromSeconds(3), overall.Token);
            using var poll = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://generativelanguage.googleapis.com/v1beta/interactions/{Uri.EscapeDataString(interactionId)}");
            poll.Headers.Add("x-goog-api-key", provider.ApiKey);
            using HttpResponseMessage response = await Client.SendAsync(poll, overall.Token);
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

    private HttpRequestMessage BuildGeminiRequest(ProviderSettings provider) // Builds one Gemini request
    {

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

        var body = new
        {
            model = provider.Model,
            input = prompt,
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
