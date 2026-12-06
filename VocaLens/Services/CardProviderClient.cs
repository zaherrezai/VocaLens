using System.Net.Http.Json;
using System.Text.Json;
using VocaLens.ViewModels;
using static VocaLens.ViewModels.CardResponse;

namespace VocaLens.Services;

internal sealed class CardProviderClient(string providerName, string prompt, Guid[] expectedIds, Action<string> report)
{
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static string CreatePrompt(string context, IEnumerable<CardDraft> cards, string sourceLanguage, string targetLanguage) // Captures the request content
    {
        var input = new
        {
            sourceLanguage,
            targetLanguage,
            context = string.IsNullOrWhiteSpace(context) ? null : context,
            cards = cards.Select(card => new
            {
                card.Id, card.OriginalText, textForCompletion = card.CardTitle,
                card.CardType, card.Lemma, card.PartOfSpeech,
                card.Translation, card.Definition, card.DefinitionLanguage,
                hasExamples = card.Examples.Count > 0 || card.DictionaryExamples.Count > 0
            })
        };
        return BuildPrompt(input);
    }

    internal async Task<string> SendAsync(ProviderSettings provider, CancellationToken cancellationToken) // Sends with limited retries
    {
        bool gemini = providerName == "Google Gemini";

        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        int attempts = maxRetries + 1;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            report($"{providerName}: attempt {attempt} of {attempts}...");
            using var request = gemini ? BuildGeminiRequest(provider) : BuildOpenAiRequest(provider, providerName == "Custom");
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
            background = false,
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
        request.Headers.Add("Api-Revision", "2026-05-20");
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
                    schema = GeminiSchema(custom ? null : expectedIds)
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
