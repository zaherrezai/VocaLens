using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VocaLens.Models;

namespace VocaLens.Mcp.Cards;

/// <inheritdoc cref="ICardFields"/>
internal sealed class CardFields : ICardFields
{
    /// <summary>Longest text a single field may hold.</summary>
    internal const int MaxTextLength = 4000;

    /// <summary>Most entries a list field may hold.</summary>
    internal const int MaxListItems = 100;

    private static readonly string[] ReadableFieldNames =
    [
        "id", "version", "word", "originalText", "lemma", "partOfSpeech", "cardType",
        "translation", "definition", "definitionTranslation", "colloquialMeaning",
        "article", "plural", "genitive", "partizipII", "praeteritum", "auxiliaryVerb",
        "grammarNotes", "grammarTags", "languageLevel", "pronunciation", "hyphenation", "etymology",
        "synonyms", "antonyms", "meaningSynonyms", "meaningAntonyms", "relatedWords", "wordFamily",
        "prepositions", "examples", "exampleSentences", "dictionaryForms", "tags",
        "isFavorite", "isUrgent", "needsAttention", "hasManualEdits",
        "sourceLanguage", "translationLanguage", "deckIds",
        "createdAt", "reviewCount", "lastReviewedAt", "difficulty"
    ];

    private static readonly string[] ClearableFieldNames =
    [
        "word", "lemma", "partOfSpeech", "translation", "definition", "definitionTranslation",
        "colloquialMeaning", "article", "plural", "genitive", "partizipII", "praeteritum",
        "auxiliaryVerb", "grammarNotes", "languageLevel", "pronunciation", "hyphenation", "etymology",
        "synonyms", "antonyms", "relatedWords", "wordFamily", "prepositions", "examples",
        "exampleSentences", "tags"
    ];

    /// <inheritdoc/>
    public IReadOnlyList<string> ReadableFields => ReadableFieldNames;

    /// <inheritdoc/>
    public IReadOnlyList<string> ClearableFields => ClearableFieldNames;

    /// <inheritdoc/>
    public object? Read(Card card, string field)
    {
        switch (field)
        {
            case "id": return card.Id.ToString();
            case "version": return Version(card);
            case "word": return card.DisplayText;
            case "originalText": return card.OriginalText;
            case "lemma": return card.Lemma;
            case "partOfSpeech": return card.PartOfSpeech;
            case "cardType": return card.CardType == CardType.Phrase ? "phrase" : "word";
            case "translation": return card.Translation;
            case "definition": return card.Definition;
            case "definitionTranslation": return card.DefinitionTranslation;
            case "colloquialMeaning": return card.ColloquialMeaning;
            case "article": return card.Article;
            case "plural": return card.Plural;
            case "genitive": return card.Genitive;
            case "partizipII": return card.PartizipII;
            case "praeteritum": return card.Praeteritum;
            case "auxiliaryVerb": return card.AuxiliaryVerb;
            case "grammarNotes": return card.GrammarNotes;
            case "grammarTags": return card.GrammarTags;
            case "languageLevel": return card.LanguageLevel;
            case "pronunciation": return card.Pronunciation;
            case "hyphenation": return card.Hyphenation;
            case "etymology": return card.Etymology;
            case "synonyms": return card.EntrySynonyms;
            case "antonyms": return card.EntryAntonyms;
            case "meaningSynonyms": return card.Synonyms;
            case "meaningAntonyms": return card.Antonyms;
            case "relatedWords": return card.RelatedWords;
            case "wordFamily": return card.WordFamily ?? new List<string>();
            case "prepositions": return card.Prepositions;
            case "examples": return card.Examples;
            case "exampleSentences": return ReadExampleSentences(card);
            case "dictionaryForms": return ReadDictionaryForms(card);
            case "tags": return card.Tags;
            case "isFavorite": return card.IsFavorite;
            case "isUrgent": return card.IsUrgent;
            case "needsAttention": return card.NeedsAttention;
            case "hasManualEdits": return card.HasManualEdits;
            case "sourceLanguage": return card.SourceLanguage;
            case "translationLanguage": return card.TranslationLanguage;
            case "createdAt": return card.CreatedAt;
            case "reviewCount": return card.ReviewCount;
            case "lastReviewedAt": return card.LastReviewedAt;
            case "difficulty": return card.ReviewDifficulty;
            default: throw new ArgumentException($"Unknown field \"{field}\".");
        }
    }

    /// <inheritdoc/>
    public bool IsEmpty(Card card, string field)
    {
        if (field == "anyExample")
        {
            return card.Examples.All(string.IsNullOrWhiteSpace) && card.DictionaryExamples.Count == 0;
        }

        object? value = Read(card, field);
        if (value == null)
        {
            return true;
        }
        if (value is string text)
        {
            return string.IsNullOrWhiteSpace(text);
        }
        if (value is System.Collections.ICollection list)
        {
            return list.Count == 0;
        }
        return false;
    }

    /// <inheritdoc/>
    public List<string> Validate(CardInput input)
    {
        var problems = new List<string>();

        if (input.Word != null && string.IsNullOrWhiteSpace(input.Word))
        {
            problems.Add("word must not be empty. Use clearFields [\"word\"] to go back to the original text.");
        }
        CheckText(problems, "word", input.Word);
        CheckText(problems, "lemma", input.Lemma);
        CheckText(problems, "partOfSpeech", input.PartOfSpeech);
        CheckText(problems, "translation", input.Translation);
        CheckText(problems, "definition", input.Definition);
        CheckText(problems, "definitionTranslation", input.DefinitionTranslation);
        CheckText(problems, "colloquialMeaning", input.ColloquialMeaning);
        CheckText(problems, "article", input.Article);
        CheckText(problems, "plural", input.Plural);
        CheckText(problems, "genitive", input.Genitive);
        CheckText(problems, "partizipII", input.PartizipII);
        CheckText(problems, "praeteritum", input.Praeteritum);
        CheckText(problems, "auxiliaryVerb", input.AuxiliaryVerb);
        CheckText(problems, "grammarNotes", input.GrammarNotes);
        CheckText(problems, "languageLevel", input.LanguageLevel);
        CheckText(problems, "pronunciation", input.Pronunciation);
        CheckText(problems, "hyphenation", input.Hyphenation);
        CheckText(problems, "etymology", input.Etymology);
        CheckLanguage(problems, "sourceLanguage", input.SourceLanguage);
        CheckLanguage(problems, "translationLanguage", input.TranslationLanguage);

        CheckList(problems, "synonyms", input.Synonyms);
        CheckList(problems, "antonyms", input.Antonyms);
        CheckList(problems, "relatedWords", input.RelatedWords);
        CheckList(problems, "wordFamily", input.WordFamily);
        CheckList(problems, "prepositions", input.Prepositions);
        CheckList(problems, "tags", input.Tags);
        CheckList(problems, "examples", input.Examples);

        if (input.ExampleSentences != null)
        {
            if (input.ExampleSentences.Count > MaxListItems)
            {
                problems.Add($"exampleSentences: at most {MaxListItems} entries.");
            }
            foreach (ExampleSentence example in input.ExampleSentences)
            {
                if (string.IsNullOrWhiteSpace(example.Text))
                {
                    problems.Add("exampleSentences: every entry needs a text.");
                }
                CheckText(problems, "exampleSentences.text", example.Text);
                CheckText(problems, "exampleSentences.translation", example.Translation);
            }
        }

        if (input.CardType != null && input.CardType != "word" && input.CardType != "phrase")
        {
            problems.Add("cardType must be \"word\" or \"phrase\".");
        }

        return problems;
    }

    /// <inheritdoc/>
    public void Apply(Card card, CardInput input)
    {
        if (input.Word != null)
        {
            string word = Clean(input.Word)!;
            card.CorrectedText = word == card.OriginalText ? null : word;
        }
        if (input.Lemma != null) card.Lemma = Clean(input.Lemma);
        if (input.PartOfSpeech != null) card.PartOfSpeech = Clean(input.PartOfSpeech)?.ToLowerInvariant();
        if (input.Translation != null) card.Translation = Clean(input.Translation);
        if (input.Definition != null)
        {
            card.Definition = Clean(input.Definition);
            card.DefinitionLanguage = card.SourceLanguage;
        }
        if (input.DefinitionTranslation != null) card.DefinitionTranslation = Clean(input.DefinitionTranslation);
        if (input.ColloquialMeaning != null) card.ColloquialMeaning = Clean(input.ColloquialMeaning);
        if (input.Article != null) card.Article = Clean(input.Article);
        if (input.Plural != null) card.Plural = Clean(input.Plural);
        if (input.Genitive != null) card.Genitive = Clean(input.Genitive);
        if (input.PartizipII != null) card.PartizipII = Clean(input.PartizipII);
        if (input.Praeteritum != null) card.Praeteritum = Clean(input.Praeteritum);
        if (input.AuxiliaryVerb != null) card.AuxiliaryVerb = Clean(input.AuxiliaryVerb);
        if (input.GrammarNotes != null) card.GrammarNotes = Clean(input.GrammarNotes);
        if (input.LanguageLevel != null) card.LanguageLevel = Clean(input.LanguageLevel);
        if (input.Pronunciation != null) card.Pronunciation = Clean(input.Pronunciation);
        if (input.Hyphenation != null) card.Hyphenation = Clean(input.Hyphenation);
        if (input.Etymology != null) card.Etymology = Clean(input.Etymology);
        if (input.SourceLanguage != null) card.SourceLanguage = Clean(input.SourceLanguage)!.ToLowerInvariant();
        if (input.TranslationLanguage != null) card.TranslationLanguage = Clean(input.TranslationLanguage)!.ToLowerInvariant();

        if (input.Synonyms != null) card.EntrySynonyms = CleanList(input.Synonyms);
        if (input.Antonyms != null) card.EntryAntonyms = CleanList(input.Antonyms);
        if (input.RelatedWords != null) card.RelatedWords = CleanList(input.RelatedWords);
        if (input.WordFamily != null) card.WordFamily = CleanList(input.WordFamily);
        if (input.Prepositions != null) card.Prepositions = CleanList(input.Prepositions);
        if (input.Tags != null) card.Tags = CleanList(input.Tags);
        if (input.Examples != null) card.Examples = CleanList(input.Examples);

        if (input.ExampleSentences != null)
        {
            var examples = new List<DictionaryExample>();
            foreach (ExampleSentence example in input.ExampleSentences)
            {
                // The same shape the app's edit page uses for an example typed by the user.
                examples.Add(new DictionaryExample(Clean(example.Text)!, Clean(example.Translation),
                    card.SourceLanguage, card.TranslationLanguage));
            }
            card.DictionaryExamples = examples;
        }

        if (input.IsFavorite != null) card.IsFavorite = input.IsFavorite.Value;
        if (input.IsUrgent != null) card.IsUrgent = input.IsUrgent.Value;
    }

    /// <inheritdoc/>
    public void Clear(Card card, string field)
    {
        switch (field)
        {
            case "word": card.CorrectedText = null; break;
            case "lemma": card.Lemma = null; break;
            case "partOfSpeech": card.PartOfSpeech = null; break;
            case "translation": card.Translation = null; break;
            case "definition": card.Definition = null; card.DefinitionLanguage = null; break;
            case "definitionTranslation": card.DefinitionTranslation = null; break;
            case "colloquialMeaning": card.ColloquialMeaning = null; break;
            case "article": card.Article = null; break;
            case "plural": card.Plural = null; break;
            case "genitive": card.Genitive = null; break;
            case "partizipII": card.PartizipII = null; break;
            case "praeteritum": card.Praeteritum = null; break;
            case "auxiliaryVerb": card.AuxiliaryVerb = null; break;
            case "grammarNotes": card.GrammarNotes = null; break;
            case "languageLevel": card.LanguageLevel = null; break;
            case "pronunciation": card.Pronunciation = null; break;
            case "hyphenation": card.Hyphenation = null; break;
            case "etymology": card.Etymology = null; break;
            case "synonyms": card.EntrySynonyms = new List<string>(); break;
            case "antonyms": card.EntryAntonyms = new List<string>(); break;
            case "relatedWords": card.RelatedWords = new List<string>(); break;
            case "wordFamily": card.WordFamily = null; break;
            case "prepositions": card.Prepositions = new List<string>(); break;
            case "examples": card.Examples = new List<string>(); break;
            case "exampleSentences": card.DictionaryExamples = new List<DictionaryExample>(); break;
            case "tags": card.Tags = new List<string>(); break;
            default: throw new ArgumentException($"The field \"{field}\" cannot be cleared.");
        }
    }

    /// <inheritdoc/>
    public string Version(Card card)
    {
        string json = JsonSerializer.Serialize(card);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    private static List<ExampleSentence> ReadExampleSentences(Card card)
    {
        var result = new List<ExampleSentence>();
        foreach (DictionaryExample example in card.DictionaryExamples)
        {
            result.Add(new ExampleSentence { Text = example.Text, Translation = example.Translation });
        }
        return result;
    }

    private static List<object> ReadDictionaryForms(Card card)
    {
        var result = new List<object>();
        foreach (DictionaryForm form in card.DictionaryForms)
        {
            result.Add(new { text = form.Text, tags = form.Tags });
        }
        return result;
    }

    private static void CheckText(List<string> problems, string field, string? value)
    {
        if (value != null && value.Length > MaxTextLength)
        {
            problems.Add($"{field}: at most {MaxTextLength} characters.");
        }
    }

    private static void CheckLanguage(List<string> problems, string field, string? value)
    {
        if (value != null && (value.Trim().Length < 2 || value.Trim().Length > 10))
        {
            problems.Add($"{field}: use a short language code such as de, fa or en.");
        }
    }

    private static void CheckList(List<string> problems, string field, List<string>? values)
    {
        if (values == null)
        {
            return;
        }
        if (values.Count > MaxListItems)
        {
            problems.Add($"{field}: at most {MaxListItems} entries.");
        }
        foreach (string value in values)
        {
            CheckText(problems, field, value);
        }
    }

    /// <summary>Trims the text; empty text becomes null.</summary>
    private static string? Clean(string? value)
    {
        if (value == null)
        {
            return null;
        }
        string trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    /// <summary>Trims every entry and drops empty ones.</summary>
    private static List<string> CleanList(List<string> values)
    {
        var result = new List<string>();
        foreach (string value in values)
        {
            string? cleaned = Clean(value);
            if (cleaned != null)
            {
                result.Add(cleaned);
            }
        }
        return result;
    }
}
