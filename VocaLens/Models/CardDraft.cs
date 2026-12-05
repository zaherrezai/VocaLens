using System.ComponentModel;
using System.Text.Json.Serialization;
using VocaLens.Models;

namespace VocaLens.ViewModels;

internal sealed class CardDraft : INotifyPropertyChanged
{
    [JsonConstructor]
    public CardDraft(CardType cardType, string originalText, IReadOnlyList<int> wordIndexes) // Stores a card draft
    {
        Id = Guid.NewGuid();
        CardType = cardType;
        OriginalText = originalText;
        WordIndexes = wordIndexes;
        CreatedAt = DateTimeOffset.Now;
    }

    public Guid Id { get; init; }
    public string OriginalText { get; }
    public string? CorrectedText { get; set; }
    public string? Lemma { get; set; }
    public CardType CardType { get; }
    public string? PartOfSpeech { get; set; }
    public string? Translation { get; set; }
    public string? Definition { get; set; }
    public string? DefinitionLanguage { get; set; }
    public string? DefinitionTranslation { get; set; }
    public string? DictionarySenseId { get; set; }
    public bool HasDictionaryRelations { get; set; }
    public List<DictionaryForm> DictionaryForms { get; set; } = [];
    public List<DictionaryExample> DictionaryExamples { get; set; } = [];
    public List<string> GrammarTags { get; set; } = [];
    public List<string> EntrySynonyms { get; set; } = [];
    public List<string> EntryAntonyms { get; set; } = [];
    public List<string> RelatedWords { get; set; } = [];
    public string? Hyphenation { get; set; }
    public string? Etymology { get; set; }
    public string? DictionarySourceUrl { get; set; }
    public string? ColloquialMeaning { get; set; }
    public List<string> Synonyms { get; set; } = new();
    public List<string> Antonyms { get; set; } = new();
    public List<string> Examples { get; set; } = new();
    public string? Article { get; set; }
    public string? Plural { get; set; }
    public string? PartizipII { get; set; }
    public string? Praeteritum { get; set; }
    public string? AuxiliaryVerb { get; set; }
    public List<string> Prepositions { get; set; } = new();
    public string? LanguageLevel { get; set; }
    public string? Pronunciation { get; set; }
    public List<string>? WordFamily { get; set; }
    public string? Genitive { get; set; }
    public string? GrammarNotes { get; set; }
    public bool IsFavorite { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasManualEdits { get; set; }
    public List<string> ScanFolders { get; set; } = [];
    public string SourceLanguage { get; set; } = "de";
    public string TranslationLanguage { get; set; } = "fa";
    public int ReviewCount { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
    public bool IsUrgent { get; set; }
    public int? Difficulty { get; set; }
    public int? DifficultyRating { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<string> Categories { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public IReadOnlyList<int> WordIndexes { get; }
    [JsonIgnore]
    internal bool HasLearningDetails => !string.IsNullOrWhiteSpace(Definition) ||
        Examples.Any(value => !string.IsNullOrWhiteSpace(value)) || DictionaryExamples.Count > 0 ||
        Synonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        Antonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        !string.IsNullOrWhiteSpace(GrammarNotes);
    [JsonIgnore]
    internal bool NeedsEnrichment => !HasManualEdits && (NeedsOnlineFields || (CardType == CardType.Word && !HasDictionaryRelations) ||
        (!string.IsNullOrWhiteSpace(Definition) && string.IsNullOrWhiteSpace(DefinitionTranslation) &&
            (DefinitionLanguage ?? SourceLanguage) != TranslationLanguage) ||
        DictionaryExamples.Take(3).Any(example =>
            (!example.GeneratedLocally && (example.Language ?? SourceLanguage) != "en" && string.IsNullOrWhiteSpace(example.EnglishTranslation)) ||
            example.TranslationLanguage != TranslationLanguage || string.IsNullOrWhiteSpace(example.Translation)));
    [JsonIgnore]
    internal bool NeedsOnlineFields => string.IsNullOrWhiteSpace(Translation) || string.IsNullOrWhiteSpace(Definition) || NeedsExamples;
    [JsonIgnore]
    internal bool NeedsExamples => DictionaryExamples.Count == 0 && Examples.All(string.IsNullOrWhiteSpace);
    [JsonIgnore]
    public string DisplayText => CorrectedText ?? OriginalText;
    [JsonIgnore]
    internal string CardTitle => CardType == CardType.Word &&
        string.Equals(PartOfSpeech, "verb", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(Lemma)
        ? Lemma : DisplayText;
    [JsonIgnore]
    public string WordIndexesText => string.Join(", ", WordIndexes);
    [JsonIgnore]
    public string CorrectedTextDisplay => Show(CorrectedText);
    [JsonIgnore]
    public string LemmaDisplay => Show(Lemma);
    [JsonIgnore]
    public string PartOfSpeechDisplay => Show(PartOfSpeech);
    [JsonIgnore]
    public string TranslationDisplay => Show(Translation);
    [JsonIgnore]
    public string DefinitionDisplay => Show(Definition);
    [JsonIgnore]
    public string ColloquialMeaningDisplay => Show(ColloquialMeaning);
    [JsonIgnore]
    public string SynonymsDisplay => Show(Synonyms);
    [JsonIgnore]
    public string AntonymsDisplay => Show(Antonyms);
    [JsonIgnore]
    public string ExamplesDisplay => Show(Examples);
    [JsonIgnore]
    public string ArticleDisplay => Show(Article);
    [JsonIgnore]
    public string PluralDisplay => Show(Plural);
    [JsonIgnore]
    public string PartizipIIDisplay => Show(PartizipII);
    [JsonIgnore]
    public string PraeteritumDisplay => Show(Praeteritum);
    [JsonIgnore]
    public string AuxiliaryVerbDisplay => Show(AuxiliaryVerb);
    [JsonIgnore]
    public string PrepositionsDisplay => Show(Prepositions);
    [JsonIgnore]
    public string LanguageLevelDisplay => Show(LanguageLevel);
    [JsonIgnore]
    public string GrammarNotesDisplay => Show(GrammarNotes);
    [JsonIgnore]
    public string DifficultyDisplay => ReviewDifficulty is int rating ? $"{rating}/5" : "";
    [JsonIgnore]
    internal int? ReviewDifficulty => DifficultyRating is >= 1 and <= 5
        ? DifficultyRating : Difficulty switch { 1 => 1, 2 => 3, 3 => 5, _ => null };
    [JsonIgnore]
    public string CategoriesDisplay => Show(Categories);
    [JsonIgnore]
    public string TagsDisplay => Show(Tags);
    public event PropertyChangedEventHandler? PropertyChanged;

    public static CardDraft FromWord(WordToken word) // Creates a word draft
    {
        return new CardDraft(CardType.Word, word.Text, new[] { word.Index });
    }

    public static CardDraft FromPhrase(SelectedPhrase phrase) // Creates a phrase draft
    {
        return new CardDraft(CardType.Phrase, phrase.Text, phrase.Words.Select(word => word.Index).ToArray());
    }

    public void Apply(GeminiCard value) // Applies Gemini fields
    {
        CorrectedText ??= value.CorrectedText;
        Lemma ??= value.Lemma;
        PartOfSpeech ??= value.PartOfSpeech;
        if (string.IsNullOrWhiteSpace(Translation)) Translation = value.Translation;
        if (string.IsNullOrWhiteSpace(Definition) && !string.IsNullOrWhiteSpace(value.Definition))
        {
            Definition = value.Definition;
            DefinitionLanguage = SourceLanguage;
        }
        ColloquialMeaning ??= value.ColloquialMeaning;
        if (DictionaryExamples.Count == 0 && Examples.Count == 0) Examples = value.Examples ?? [];
        Article ??= value.Article;
        Plural ??= value.Plural;
        PartizipII ??= value.PartizipII;
        Praeteritum ??= value.Praeteritum;
        AuxiliaryVerb ??= value.AuxiliaryVerb;
        if (Prepositions.Count == 0) Prepositions = value.Prepositions ?? [];
        LanguageLevel ??= value.LanguageLevel;
        Pronunciation ??= value.Pronunciation;
        WordFamily ??= value.WordFamily;
        Genitive ??= value.Genitive;
        GrammarNotes ??= value.GrammarNotes;
        foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(this))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property.Name));
        }
    }

    private static string Show(string? value) // Formats an empty value
    {
        return string.IsNullOrWhiteSpace(value) ? "Not generated" : value;
    }

    private static string Show(IEnumerable<string> values) // Formats an empty list
    {
        string text = string.Join(", ", values);
        return string.IsNullOrWhiteSpace(text) ? "Not generated" : text;
    }
}

internal enum CardType
{
    Word,
    Phrase
}
