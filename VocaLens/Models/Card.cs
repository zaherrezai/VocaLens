using System.ComponentModel;
using System.Text.Json.Serialization;
using VocaLens.Models;

namespace VocaLens.Models;

/// <summary>A saved vocabulary card: the word or phrase, its meaning, grammar, examples and practice data. Stored as JSON, so property names must not change.</summary>
internal sealed class Card : INotifyPropertyChanged
{
    private string? generationStatus;

    /// <summary>Creates a new card for the given words of the scanned text.</summary>
    [JsonConstructor]
    public Card(CardType cardType, string originalText, IReadOnlyList<int> wordIndexes)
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
    public string? GenerationStatus
    {
        get => generationStatus;
        set
        {
            if (generationStatus == value) return;
            generationStatus = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GenerationStatus)));
        }
    }
    public string? Lemma { get; set; }
    public CardType CardType { get; private set; }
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
    public bool DictionaryEntryMissing { get; set; }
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
    /// <summary>Folder names from the old flat library. Only read during migration; folders now own their cards.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ScanFolders { get; set; }
    public string SourceLanguage { get; set; } = "de";
    public string TranslationLanguage { get; set; } = "fa";
    public int ReviewCount { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
    public bool IsUrgent { get; set; }
    public int? Difficulty { get; set; }
    public int? DifficultyRating { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Folder names from the old flat library. Only read during migration; folders now own their cards.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Categories { get; set; }
    public List<string> Tags { get; set; } = new();
    public IReadOnlyList<int> WordIndexes { get; }
    [JsonIgnore]
    internal bool HasLearningDetails => !string.IsNullOrWhiteSpace(Definition) ||
        Examples.Any(value => !string.IsNullOrWhiteSpace(value)) || DictionaryExamples.Count > 0 ||
        Synonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        Antonyms.Any(value => !string.IsNullOrWhiteSpace(value)) ||
        !string.IsNullOrWhiteSpace(GrammarNotes);
    [JsonIgnore]
    internal bool NeedsEnrichment => NeedsOnlineFields ||
        (!string.IsNullOrWhiteSpace(Definition) && string.IsNullOrWhiteSpace(DefinitionTranslation) &&
            (DefinitionLanguage ?? SourceLanguage) != TranslationLanguage) ||
        DictionaryExamples.Take(3).Any(example =>
            (!example.GeneratedLocally && (example.Language ?? SourceLanguage) != "en" && string.IsNullOrWhiteSpace(example.EnglishTranslation)) ||
            example.TranslationLanguage != TranslationLanguage || string.IsNullOrWhiteSpace(example.Translation));
    /// <summary>
    /// True when the card is shown red: a word the dictionary could not find (often an OCR misread)
    /// that no AI has filled yet. Once AI adds a translation and a meaning, the card stops being red.
    /// Missing extras such as examples do not make a card red.
    /// </summary>
    [JsonIgnore]
    internal bool NeedsAttention => DictionaryEntryMissing &&
        (string.IsNullOrWhiteSpace(Translation) || string.IsNullOrWhiteSpace(Definition));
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
    public string TagsDisplay => Show(Tags);
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Clears all generated fields so the card can be filled again for a new title. Returns an action that restores the old values.</summary>
    internal Action PrepareForTitleRetry(string title, CardType type)
    {
        var restore = new List<Action>();
        void Reset<T>(T current, Action<T> setter, T empty)
        {
            restore.Add(() => setter(current));
            setter(empty);
        }

        Reset(CorrectedText, value => CorrectedText = value, title == OriginalText ? null : title);
        Reset(CardType, value => CardType = value, type);
        Reset(Lemma, value => Lemma = value, null);
        Reset(PartOfSpeech, value => PartOfSpeech = value, null);
        Reset(Translation, value => Translation = value, null);
        Reset(Definition, value => Definition = value, null);
        Reset(DefinitionLanguage, value => DefinitionLanguage = value, null);
        Reset(DefinitionTranslation, value => DefinitionTranslation = value, null);
        Reset(DictionarySenseId, value => DictionarySenseId = value, null);
        Reset(HasDictionaryRelations, value => HasDictionaryRelations = value, false);
        Reset(DictionaryForms, value => DictionaryForms = value, []);
        Reset(DictionaryExamples, value => DictionaryExamples = value, []);
        Reset(GrammarTags, value => GrammarTags = value, []);
        Reset(EntrySynonyms, value => EntrySynonyms = value, []);
        Reset(EntryAntonyms, value => EntryAntonyms = value, []);
        Reset(RelatedWords, value => RelatedWords = value, []);
        Reset(Hyphenation, value => Hyphenation = value, null);
        Reset(Etymology, value => Etymology = value, null);
        Reset(DictionarySourceUrl, value => DictionarySourceUrl = value, null);
        Reset(DictionaryEntryMissing, value => DictionaryEntryMissing = value, true);
        Reset(ColloquialMeaning, value => ColloquialMeaning = value, null);
        Reset(Synonyms, value => Synonyms = value, []);
        Reset(Antonyms, value => Antonyms = value, []);
        Reset(Examples, value => Examples = value, []);
        Reset(Article, value => Article = value, null);
        Reset(Plural, value => Plural = value, null);
        Reset(PartizipII, value => PartizipII = value, null);
        Reset(Praeteritum, value => Praeteritum = value, null);
        Reset(AuxiliaryVerb, value => AuxiliaryVerb = value, null);
        Reset(Prepositions, value => Prepositions = value, []);
        Reset(LanguageLevel, value => LanguageLevel = value, null);
        Reset(Pronunciation, value => Pronunciation = value, null);
        Reset(WordFamily, value => WordFamily = value, null);
        Reset(Genitive, value => Genitive = value, null);
        Reset(GrammarNotes, value => GrammarNotes = value, null);
        return () => { foreach (var action in restore.AsEnumerable().Reverse()) action(); };
    }

    /// <summary>Creates a word draft.</summary>
    public static Card FromWord(WordToken word)
    {
        return new Card(CardType.Word, word.Text, new[] { word.Index });
    }

    /// <summary>Creates a phrase draft.</summary>
    public static Card FromPhrase(SelectedPhrase phrase)
    {
        return new Card(CardType.Phrase, phrase.Text, phrase.Words.Select(word => word.Index).ToArray());
    }

    /// <summary>Applies Gemini fields.</summary>
    public void Apply(GeminiCard value)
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

    /// <summary>Formats an empty value.</summary>
    private static string Show(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Not generated" : value;
    }

    /// <summary>Formats an empty list.</summary>
    private static string Show(IEnumerable<string> values)
    {
        string text = string.Join(", ", values);
        return string.IsNullOrWhiteSpace(text) ? "Not generated" : text;
    }
}

/// <summary>Whether a card is for a single word or for a phrase.</summary>
internal enum CardType
{
    Word,
    Phrase
}
