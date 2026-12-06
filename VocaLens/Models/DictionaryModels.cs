namespace VocaLens.Models;

internal sealed record DictionaryQuery(string Text, string SourceLanguage, string TargetLanguage, int Limit = 10);

internal sealed record DictionaryLookupMatch(string QueryText, string Headword, string? Lemma, string? PartOfSpeech);

internal sealed record DictionaryForm(string Text, IReadOnlyList<string> Tags);

internal sealed record DictionaryExample(string Text, string? Translation, string? Language = null,
    string? TranslationLanguage = null, string? Reference = null, string? EnglishTranslation = null,
    bool GeneratedLocally = false);

internal sealed record DictionaryEntryDetails(string? Pronunciation, string? Hyphenation, string? Etymology,
    IReadOnlyList<string> Synonyms, IReadOnlyList<string> Antonyms, IReadOnlyList<string> Related,
    IReadOnlyList<string> Derived, string? SourceUrl = null);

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

internal sealed record DictionaryEntry(
    string Headword,
    string? Lemma,
    string? PartOfSpeech,
    string SourceLanguage,
    IReadOnlyList<DictionarySense> Senses,
    IReadOnlyList<DictionaryForm>? Forms = null,
    DictionaryEntryDetails? Details = null);
