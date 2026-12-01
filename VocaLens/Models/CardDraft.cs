using System.ComponentModel;
using System.Text.Json.Serialization;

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
    public List<string> ScanFolders { get; set; } = [];
    public string SourceLanguage { get; set; } = "de";
    public string TranslationLanguage { get; set; } = "fa";
    public int ReviewCount { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
    public bool IsUrgent { get; set; }
    public int? Difficulty { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<string> Categories { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public IReadOnlyList<int> WordIndexes { get; }
    [JsonIgnore]
    internal bool HasLearningDetails => !string.IsNullOrWhiteSpace(Definition) ||
        Examples.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        Synonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        Antonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        !string.IsNullOrWhiteSpace(GrammarNotes);
    [JsonIgnore]
    public string DisplayText => CorrectedText ?? OriginalText;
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
    public string DifficultyDisplay => Difficulty?.ToString() ?? "Not generated";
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
        CorrectedText = value.CorrectedText;
        Lemma = value.Lemma;
        PartOfSpeech = value.PartOfSpeech;
        Translation = value.Translation;
        Definition = value.Definition;
        ColloquialMeaning = value.ColloquialMeaning;
        Synonyms = value.Synonyms ?? new();
        Antonyms = value.Antonyms ?? new();
        Examples = value.Examples ?? new();
        Article = value.Article;
        Plural = value.Plural;
        PartizipII = value.PartizipII;
        Praeteritum = value.Praeteritum;
        AuxiliaryVerb = value.AuxiliaryVerb;
        Prepositions = value.Prepositions ?? new();
        LanguageLevel = value.LanguageLevel;
        Pronunciation = value.Pronunciation;
        WordFamily = value.WordFamily;
        Genitive = value.Genitive;
        GrammarNotes = value.GrammarNotes;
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
