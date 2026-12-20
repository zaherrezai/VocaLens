using System.ComponentModel;
using System.Text.Json.Serialization;

namespace VocaLens.Mcp.Cards;

/// <summary>
/// Card fields an AI may write. Every field is optional: a field that is left out (null) is not changed.
/// To empty a field on purpose, name it in "clearFields" of an update.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] // Unknown field names are refused, not ignored.
internal sealed class CardInput
{
    [Description("The word or phrase as it should appear on the card, e.g. \"aufgeben\" or \"in Frage kommen\". Required when creating.")]
    public string? Word { get; set; }

    [Description("Dictionary form, e.g. the infinitive of a verb.")]
    public string? Lemma { get; set; }

    [Description("Part of speech code: noun, verb, adj, adv, phrase, prep, conj, pron, det, num, intj, particle, name.")]
    public string? PartOfSpeech { get; set; }

    [Description("\"word\" or \"phrase\". Default: phrase when the text has a space, otherwise word.")]
    public string? CardType { get; set; }

    [Description("Meaning in the translation language (usually Persian).")]
    public string? Translation { get; set; }

    [Description("Short definition in the source language (usually German).")]
    public string? Definition { get; set; }

    [Description("The definition translated into the translation language.")]
    public string? DefinitionTranslation { get; set; }

    [Description("Everyday or colloquial meaning.")]
    public string? ColloquialMeaning { get; set; }

    [Description("Article for nouns: der, die or das.")]
    public string? Article { get; set; }

    [Description("Plural form for nouns.")]
    public string? Plural { get; set; }

    [Description("Genitive singular for nouns.")]
    public string? Genitive { get; set; }

    [Description("Partizip II for verbs, e.g. \"aufgegeben\".")]
    public string? PartizipII { get; set; }

    [Description("Präteritum for verbs, e.g. \"gab auf\".")]
    public string? Praeteritum { get; set; }

    [Description("Auxiliary verb for the perfect tense: haben or sein.")]
    public string? AuxiliaryVerb { get; set; }

    [Description("Free grammar notes, e.g. \"trennbar: auf·geben\" or case information.")]
    public string? GrammarNotes { get; set; }

    [Description("CEFR level such as B2 or C1.")]
    public string? LanguageLevel { get; set; }

    [Description("Pronunciation, e.g. IPA.")]
    public string? Pronunciation { get; set; }

    [Description("Hyphenation, e.g. \"auf·ge·ben\".")]
    public string? Hyphenation { get; set; }

    [Description("Short word origin.")]
    public string? Etymology { get; set; }

    [Description("Source language code. Default: de.")]
    public string? SourceLanguage { get; set; }

    [Description("Translation language code. Default: fa.")]
    public string? TranslationLanguage { get; set; }

    [Description("Synonyms of the word (the \"Synonyms\" list in the app). Replaces the whole list.")]
    public List<string>? Synonyms { get; set; }

    [Description("Antonyms of the word (the \"Antonyms\" list in the app). Replaces the whole list.")]
    public List<string>? Antonyms { get; set; }

    [Description("Related words. Replaces the whole list.")]
    public List<string>? RelatedWords { get; set; }

    [Description("Prepositions used with the word, e.g. \"auf + Akk.\". Replaces the whole list.")]
    public List<string>? Prepositions { get; set; }

    [Description("Words of the same family. Replaces the whole list.")]
    public List<string>? WordFamily { get; set; }

    [Description("Tags. Replaces the whole list.")]
    public List<string>? Tags { get; set; }

    [Description("Example sentences without translation. Replaces the whole list.")]
    public List<string>? Examples { get; set; }

    [Description("Example sentences with their translation. Replaces the whole list, so send every sentence that should stay.")]
    public List<ExampleSentence>? ExampleSentences { get; set; }

    [Description("Marks the card as a favorite.")]
    public bool? IsFavorite { get; set; }

    [Description("Marks the card as urgent to practice.")]
    public bool? IsUrgent { get; set; }
}

/// <summary>An example sentence with its translation.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] // Unknown field names are refused, not ignored.
internal sealed class ExampleSentence
{
    [Description("The sentence in the source language.")]
    public string Text { get; set; } = "";

    [Description("The sentence in the translation language.")]
    public string? Translation { get; set; }
}

/// <summary>One change request for update_cards.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] // Unknown field names are refused, not ignored.
internal sealed class CardUpdate
{
    [Description("Id of the card to change.")]
    public string CardId { get; set; } = "";

    [Description("The card's version from get_cards. The change is refused when the card changed since.")]
    public string ExpectedVersion { get; set; } = "";

    [Description("Fields to set. Fields that are not sent stay as they are.")]
    public CardInput? Changes { get; set; }

    [Description("Names of fields to empty on purpose, e.g. [\"plural\"].")]
    public List<string>? ClearFields { get; set; }

    [Description("Optional deck id to move the card to. The card leaves all its other decks.")]
    public string? MoveToDeckId { get; set; }
}

/// <summary>One card to delete, with the version the AI last saw.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] // Unknown field names are refused, not ignored.
internal sealed class CardToDelete
{
    [Description("Id of the card to delete.")]
    public string CardId { get; set; } = "";

    [Description("The card's version from get_cards.")]
    public string ExpectedVersion { get; set; } = "";
}

/// <summary>Filters for get_cards. All filters that are set must match.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)] // Unknown field names are refused, not ignored.
internal sealed class CardFilter
{
    [Description("Only these part of speech codes, e.g. verb or noun.")]
    public string? PartOfSpeech { get; set; }

    [Description("\"word\" or \"phrase\".")]
    public string? CardType { get; set; }

    [Description("true: only separable verbs (grammar notes say \"trennbar\"). false: only cards that are not separable.")]
    public bool? Separable { get; set; }

    [Description("Only cards where all of these fields are empty, e.g. [\"exampleSentences\", \"partizipII\"]. Use \"anyExample\" for cards with no example at all.")]
    public List<string>? MissingFields { get; set; }

    [Description("Only favorites (true) or only non-favorites (false).")]
    public bool? IsFavorite { get; set; }

    [Description("Only urgent cards (true) or only non-urgent cards (false).")]
    public bool? IsUrgent { get; set; }

    [Description("Only cards shown red in the app (true): not found in the dictionary and still without translation or definition.")]
    public bool? NeedsAttention { get; set; }

    [Description("Only cards that have this tag (exact text, case ignored).")]
    public string? Tag { get; set; }
}
