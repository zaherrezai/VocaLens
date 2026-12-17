

namespace VocaLens.Models;

/// <summary>The list of cards an AI provider returns as JSON.</summary>
internal sealed class GeminiCardResponse
{
    public List<GeminiCard> Cards { get; set; } = new();
}

/// <summary>One card as returned by an AI provider (Gemini, OpenAI or a compatible server).</summary>
internal sealed class GeminiCard
{
    public Guid Id { get; set; }
    public string OriginalText { get; set; } = string.Empty;
    public string? CorrectedText { get; set; }
    public string? Lemma { get; set; }
    public CardType CardType { get; set; }
    public string? PartOfSpeech { get; set; }
    public string? Translation { get; set; }
    public string? Definition { get; set; }
    public string? ColloquialMeaning { get; set; }
    public List<string>? Synonyms { get; set; }
    public List<string>? Antonyms { get; set; }
    public List<string>? Examples { get; set; }
    public string? Article { get; set; }
    public string? Plural { get; set; }
    public string? PartizipII { get; set; }
    public string? Praeteritum { get; set; }
    public string? AuxiliaryVerb { get; set; }
    public List<string>? Prepositions { get; set; }
    public string? LanguageLevel { get; set; }
    public string? Pronunciation { get; set; }
    public List<string>? WordFamily { get; set; }
    public string? Genitive { get; set; }
    public string? GrammarNotes { get; set; }
}

/// <summary>Optional local file (gemini.local.json) with provider keys and models for development.</summary>
internal sealed class AiSettingsFile
{
    public string Provider { get; set; } = "Google Gemini";
    public string? ApiKey { get; set; }
    public ProviderSettings Gemini { get; set; } = new() { Model = "gemini-3.8-flash" };
    public ProviderSettings OpenAI { get; set; } = new();
    public ProviderSettings Custom { get; set; } = new();
}

/// <summary>Connection settings for one AI provider.</summary>
internal sealed class ProviderSettings
{
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }
    public int? TimeoutSeconds { get; set; }
    public int? MaxRetries { get; set; }
}
