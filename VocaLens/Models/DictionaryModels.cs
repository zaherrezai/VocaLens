namespace VocaLens.Models;

internal sealed record DictionaryQuery(string Text, string SourceLanguage, string TargetLanguage, int Limit = 10);

internal sealed record DictionarySense(
    string? Definition,
    string? Translation,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> Synonyms,
    IReadOnlyList<string> Antonyms,
    string? Grammar);

internal sealed record DictionaryEntry(
    string Headword,
    string? Lemma,
    string? PartOfSpeech,
    string SourceLanguage,
    IReadOnlyList<DictionarySense> Senses);
