using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace VocaLens.Services.LocalAi;

/// <summary>Everything the local model writes for one vocabulary card.</summary>
internal sealed class LocalModelCardAnswer
{
    /// <summary>noun, verb, adjective, adverb, phrase or other.</summary>
    [JsonPropertyName("partOfSpeech")] public string? PartOfSpeech { get; set; }

    /// <summary>The meaning in the target language, for example Persian.</summary>
    [JsonPropertyName("translation")] public string? Translation { get; set; }

    /// <summary>der, die or das for German nouns, otherwise empty.</summary>
    [JsonPropertyName("article")] public string? Article { get; set; }

    /// <summary>The plural of a noun, otherwise empty.</summary>
    [JsonPropertyName("plural")] public string? Plural { get; set; }

    /// <summary>A short definition in the source language.</summary>
    [JsonPropertyName("definition")] public string? Definition { get; set; }

    /// <summary>Example sentences with their translation.</summary>
    [JsonPropertyName("examples")] public List<LocalModelExample> Examples { get; set; } = [];
}

/// <summary>One example sentence from the local model.</summary>
internal sealed class LocalModelExample
{
    /// <summary>The sentence in the source language.</summary>
    [JsonPropertyName("text")] public string? Text { get; set; }

    /// <summary>The sentence in the target language.</summary>
    [JsonPropertyName("translation")] public string? Translation { get; set; }
}

/// <summary>
/// Writes the questions for the local model and reads its answers.
/// The prompts are short on purpose: small models follow short, clear instructions better, and phones are slow.
/// </summary>
internal sealed class LocalModelPrompts
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    // Writes Persian and German letters as they are, not as \u escapes, so the model can read them.
    private static readonly JsonSerializerOptions ListJsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>The question that asks for all card fields of one word or expression.</summary>
    /// <param name="text">The word or expression, for example "endgültig".</param>
    /// <param name="sourceLanguage">Name of the source language, for example "German".</param>
    /// <param name="targetLanguage">Name of the target language, for example "Persian".</param>
    /// <param name="context">The scanned text, used to find the right meaning. Can be empty.</param>
    internal LocalModelQuestion CardQuestion(string text, string sourceLanguage, string targetLanguage, string context)
    {
        string instructions = $"You are a {sourceLanguage}-{targetLanguage} dictionary for language learners.";
        string sentence = FindSentence(text, context);
        string question =
            $"{sourceLanguage} entry: \"{text}\"\n" +
            (sentence.Length > 0 ? $"Use the meaning it has in this sentence: \"{sentence}\"\n" : "") +
            "Return only one JSON object with these fields:\n" +
            "\"partOfSpeech\": one of noun, verb, adjective, adverb, phrase, other\n" +
            $"\"translation\": the {targetLanguage} meaning, 1 to 3 short words\n" +
            "\"article\": der, die or das for a noun, otherwise an empty text\n" +
            "\"plural\": the plural of a noun, otherwise an empty text\n" +
            $"\"examples\": a list with two objects, each with \"text\" (a short natural {sourceLanguage} sentence " +
            $"using the entry) and \"translation\" (its {targetLanguage} translation)";
        return new LocalModelQuestion(instructions, question, 400);
    }

    /// <summary>
    /// The question that asks for a short definition in the source language.
    /// It is a separate question, because inside the card question small models often wrote the definition
    /// in the wrong language. For German the question itself is German, which keeps the answer German.
    /// </summary>
    internal LocalModelQuestion DefinitionQuestion(string text, string sourceLanguage, string context)
    {
        string sentence = FindSentence(text, context);
        if (sourceLanguage == "German")
        {
            string germanQuestion = $"Erkläre \"{text}\" in einem kurzen, einfachen deutschen Satz, ohne das Wort selbst zu benutzen." +
                (sentence.Length > 0 ? $" Gemeint ist die Bedeutung in diesem Satz: \"{sentence}\"" : "");
            return new LocalModelQuestion("Du bist ein einsprachiges deutsches Wörterbuch. Antworte nur auf Deutsch.",
                germanQuestion, 80);
        }
        string question = $"Explain \"{text}\" in one short, simple {sourceLanguage} sentence, without using the word itself." +
            (sentence.Length > 0 ? $" Use the meaning it has in this sentence: \"{sentence}\"" : "");
        return new LocalModelQuestion($"You are a monolingual {sourceLanguage} dictionary. Answer only in {sourceLanguage}.",
            question, 80);
    }

    /// <summary>The question that translates a short text, for example a definition.</summary>
    internal LocalModelQuestion TranslationQuestion(string text, string sourceLanguage, string targetLanguage)
    {
        string instructions = $"You translate from {sourceLanguage} to {targetLanguage}. Answer with the translation only.";
        string question = $"Translate to {targetLanguage}:\n{text}";
        return new LocalModelQuestion(instructions, question, 200);
    }

    /// <summary>
    /// The question that translates several short texts with one model call. One call is much faster than one call
    /// per text, because the model reads its instructions only once.
    /// </summary>
    internal LocalModelQuestion TranslationListQuestion(string[] texts, string sourceLanguage, string targetLanguage)
    {
        string instructions = $"You translate from {sourceLanguage} to {targetLanguage}.";
        string question =
            $"Translate each {sourceLanguage} text in this JSON list to {targetLanguage}.\n" +
            $"Answer only with a JSON list of {texts.Length} strings: the translations in the same order.\n" +
            JsonSerializer.Serialize(texts, ListJsonOptions);
        int maxTokens = Math.Min(1200, 120 + texts.Sum(text => text.Length));
        return new LocalModelQuestion(instructions, question, maxTokens);
    }

    /// <summary>Reads the answer of <see cref="TranslationListQuestion"/>. Returns null when the list is missing or has the wrong length.</summary>
    internal string?[]? ReadTranslationList(string answer, int expectedCount)
    {
        int start = answer.IndexOf('[');
        int end = answer.LastIndexOf(']');
        if (start < 0 || end <= start) return null;
        try
        {
            var list = JsonSerializer.Deserialize<string?[]>(answer.Substring(start, end - start + 1), JsonOptions);
            return list != null && list.Length == expectedCount ? list : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the JSON answer of <see cref="CardQuestion"/>. Returns null when it is not valid JSON.</summary>
    internal LocalModelCardAnswer? ReadCardAnswer(string answer)
    {
        int start = answer.IndexOf('{');
        int end = answer.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            return JsonSerializer.Deserialize<LocalModelCardAnswer>(answer.Substring(start, end - start + 1), JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Returns the sentence of the scanned text that contains the word, or an empty text.</summary>
    internal string FindSentence(string text, string context)
    {
        if (string.IsNullOrWhiteSpace(context)) return "";
        string[] sentences = Regex.Split(context.Replace('\n', ' '), @"(?<=[.!?;:])\s+");
        // Search with the longest word, for example "auseinandersetzen" in "sich auseinandersetzen mit".
        string searchWord = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderByDescending(word => word.Length)
            .FirstOrDefault() ?? text;
        foreach (string sentence in sentences)
        {
            if (sentence.Contains(searchWord, StringComparison.OrdinalIgnoreCase))
            {
                string clean = sentence.Trim();
                return clean.Length > 300 ? clean.Substring(0, 300) : clean;
            }
        }
        return "";
    }
}
