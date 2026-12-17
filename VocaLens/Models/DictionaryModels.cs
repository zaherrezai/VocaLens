namespace VocaLens.Models;

/// <summary>A dictionary lookup request: text, language pair and the maximum number of results.</summary>
internal sealed record DictionaryQuery(string Text, string SourceLanguage, string TargetLanguage, int Limit = 10);

/// <summary>A text that was found as a dictionary headword during phrase detection.</summary>
internal sealed record DictionaryLookupMatch(string QueryText, string Headword, string? Lemma, string? PartOfSpeech);

/// <summary>One inflected form of a word with its grammar tags, for example "ging" with "past".</summary>
internal sealed record DictionaryForm(string Text, IReadOnlyList<string> Tags);

/// <summary>An example sentence with optional translations.</summary>
internal sealed record DictionaryExample(string Text, string? Translation, string? Language = null,
    string? TranslationLanguage = null, string? Reference = null, string? EnglishTranslation = null,
    bool GeneratedLocally = false);

/// <summary>Extra entry data: pronunciation, hyphenation, etymology and source link.</summary>
internal sealed record DictionaryEntryDetails(string? Pronunciation, string? Hyphenation, string? Etymology,
    IReadOnlyList<string> Synonyms, IReadOnlyList<string> Antonyms, IReadOnlyList<string> Related,
    IReadOnlyList<string> Derived, string? SourceUrl = null);

/// <summary>One meaning of a dictionary entry with its definition, translation and examples.</summary>
internal sealed record DictionarySense(
    string? Definition,
    string? Translation,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> Synonyms,
    IReadOnlyList<string> Antonyms,
    string? Grammar,
    string? DefinitionLanguage = null,
    string? TranslatedDefinition = null,
    IReadOnlyList<DictionaryExample>? ExampleDetails = null,
    IReadOnlyList<string>? Tags = null,
    string? SourceId = null);

/// <summary>A dictionary headword with its part of speech, senses, forms and related words.</summary>
internal sealed record DictionaryEntry(
    string Headword,
    string? Lemma,
    string? PartOfSpeech,
    string SourceLanguage,
    IReadOnlyList<DictionarySense> Senses,
    IReadOnlyList<DictionaryForm>? Forms = null,
    DictionaryEntryDetails? Details = null);
