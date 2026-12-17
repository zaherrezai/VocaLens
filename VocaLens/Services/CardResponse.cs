using VocaLens.Models;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VocaLens.Services;

/// <summary>Builds the AI prompt and JSON schema, and reads and merges the AI answer into cards.</summary>
internal static class CardResponse
{
    /// <summary>Builds the shared prompt.</summary>
    internal static string BuildPrompt(object input)
    {
        return "Fill missing linguistic fields for every card. Use existing dictionary fields to identify the intended sense. " +
            "Keep id, originalText, and cardType unchanged. " +
            "Write definitions in sourceLanguage and translations in targetLanguage. Use sourceLanguage grammar and leave inapplicable fields null. " +
            "Always return empty synonyms and antonyms arrays. Return every card exactly once. Input:\n" +
            JsonSerializer.Serialize(input, JsonOptions());
    }

    /// <summary>Defines the Gemini output.</summary>
    internal static object GeminiSchema(Guid[]? expectedIds = null)
    {
        object text = new { type = "string" };
        object optionalText = new { type = new[] { "string", "null" } };
        object list = new { type = "array", items = text };
        var schema = new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                cards = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        additionalProperties = false,
                        properties = new
                        {
                            id = text, originalText = text, correctedText = optionalText, lemma = optionalText,
                            cardType = new { type = "string", @enum = new[] { "Word", "Phrase" } },
                            partOfSpeech = optionalText, translation = optionalText, definition = optionalText,
                            colloquialMeaning = optionalText, synonyms = list, antonyms = list, examples = list,
                            article = optionalText, plural = optionalText, partizipII = optionalText,
                            praeteritum = optionalText, auxiliaryVerb = optionalText, prepositions = list,
                            languageLevel = optionalText, grammarNotes = optionalText, pronunciation = optionalText, wordFamily = list, genitive = optionalText
                        },
                        required = new[] { "id", "originalText", "correctedText", "lemma", "cardType", "partOfSpeech", "translation", "definition", "colloquialMeaning", "synonyms", "antonyms", "examples", "article", "plural", "partizipII", "praeteritum", "auxiliaryVerb", "prepositions", "languageLevel", "grammarNotes", "pronunciation", "wordFamily", "genitive" }
                    }
                }
            },
            required = new[] { "cards" }
        };
        if (expectedIds == null) return schema;
        var root = JsonSerializer.SerializeToNode(schema)!;
        var cards = root["properties"]!["cards"]!;
        cards["minItems"] = expectedIds.Length;
        cards["maxItems"] = expectedIds.Length;
        cards["items"]!["properties"]!["id"]!["enum"] = JsonSerializer.SerializeToNode(expectedIds);
        return root;
    }

    /// <summary>Reads structured output.</summary>
    internal static string ReadGeminiText(string responseJson)
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        if (document.RootElement.TryGetProperty("status", out var state) && state.GetString() != "completed")
            throw new InvalidOperationException($"Gemini {state.GetString()}: {ReadSafeError(responseJson)}");
        if (!document.RootElement.TryGetProperty("steps", out JsonElement steps))
            throw new InvalidOperationException("Gemini returned no interaction steps.");
        foreach (JsonElement step in steps.EnumerateArray())
        {
            if (!step.TryGetProperty("type", out JsonElement stepType) || stepType.GetString() != "model_output") continue;
            if (!step.TryGetProperty("content", out JsonElement content)) continue;
            foreach (JsonElement block in content.EnumerateArray())
            {
                if (block.TryGetProperty("type", out JsonElement blockType) && blockType.GetString() == "text" &&
                    block.TryGetProperty("text", out JsonElement text))
                    return text.GetString() ?? throw new InvalidOperationException("Gemini returned empty output.");
            }
        }
        throw new InvalidOperationException("Gemini returned no structured output.");
    }

    /// <summary>Reads a safe provider error.</summary>
    internal static string ReadSafeError(string responseText)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(responseText);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out JsonElement message) && message.ValueKind == JsonValueKind.String)
                return Limit(message.GetString());
        }
        catch (JsonException)
        {
        }
        return "The provider returned no error details.";
    }

    /// <summary>Limits provider error text.</summary>
    internal static string Limit(string? text)
    {
        string value = string.IsNullOrWhiteSpace(text) ? "No error details returned." : text.Trim();
        return value.Length <= 240 ? value : value[..240] + "...";
    }

    /// <summary>Reads an OpenAI response.</summary>
    internal static string ReadOpenAiText(string responseJson)
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        if (!document.RootElement.TryGetProperty("output", out JsonElement output))
            throw new InvalidOperationException("Provider returned no output.");
        foreach (JsonElement item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out JsonElement content)) continue;
            foreach (JsonElement part in content.EnumerateArray())
            {
                if (part.TryGetProperty("type", out JsonElement type) && type.GetString() == "output_text" &&
                    part.TryGetProperty("text", out JsonElement text))
                    return text.GetString() ?? throw new InvalidOperationException("Provider returned empty output.");
            }
        }
        throw new InvalidOperationException("Provider returned no structured output.");
    }

    /// <summary>Validates and merges returned cards.</summary>
    internal static void MergeCards(string json, IReadOnlyCollection<Card> cards, string provider)
    {
        GeminiCardResponse? result;
        try
        {
            result = JsonSerializer.Deserialize<GeminiCardResponse>(json, JsonOptions());
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{provider} returned invalid JSON.", exception);
        }

        if (result?.Cards == null) throw new InvalidOperationException($"{provider} returned no cards.");
        if (result.Cards.GroupBy(card => card.Id).Any(group => group.Count() > 1))
            throw new InvalidOperationException($"{provider} returned duplicate card IDs.");

        Dictionary<Guid, GeminiCard> returned = result.Cards.ToDictionary(card => card.Id);
        if (returned.Count != cards.Count || cards.Any(card => !returned.ContainsKey(card.Id)))
            throw new InvalidOperationException($"{provider} returned {cards.Count(card => returned.ContainsKey(card.Id))} of {cards.Count} matching cards. No cards were changed.");

        foreach (Card card in cards)
        {
            GeminiCard value = returned[card.Id];
            if (value.CardType != card.CardType) throw new InvalidOperationException($"{provider} changed a card type.");
            if (value.OriginalText != card.OriginalText) throw new InvalidOperationException($"{provider} changed original text.");
            if (string.IsNullOrWhiteSpace(value.Translation))
                throw new InvalidOperationException($"{provider} returned an empty translation.");
        }

        foreach (Card card in cards)
        {
            card.Apply(returned[card.Id]);
        }
    }

    /// <summary>Sets JSON naming.</summary>
    internal static JsonSerializerOptions JsonOptions()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
