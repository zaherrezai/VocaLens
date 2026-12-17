namespace VocaLens.Models;

/// <summary>Which grammar information fits a part of speech (articles for nouns, verb forms for verbs …).</summary>
[Flags]
internal enum GrammarKind { None = 0, Nominal = 1, Verbal = 2, Degree = 4, Any = Nominal | Verbal | Degree }

/// <summary>Helpers that decide which grammar fields and forms to show for a part of speech.</summary>
internal static class CardGrammar
{
    /// <summary>Parts of speech the app knows, with their label and grammar kind.</summary>
    internal static readonly (string Code, string Label, GrammarKind Kind)[] Types =
    [
        ("noun", "Noun", GrammarKind.Nominal), ("name", "Proper noun", GrammarKind.Nominal),
        ("verb", "Verb", GrammarKind.Verbal), ("adj", "Adjective", GrammarKind.Degree),
        ("adv", "Adverb", GrammarKind.Degree), ("pron", "Pronoun", GrammarKind.None),
        ("det", "Determiner", GrammarKind.None), ("article", "Article", GrammarKind.None),
        ("prep", "Preposition", GrammarKind.None), ("postp", "Postposition", GrammarKind.None),
        ("conj", "Conjunction", GrammarKind.None), ("num", "Numeral", GrammarKind.None),
        ("intj", "Interjection", GrammarKind.None), ("particle", "Particle", GrammarKind.None),
        ("phrase", "Phrase", GrammarKind.None)
    ];

    /// <summary>Maps a part-of-speech name from any source to one code, for example "Substantiv" to "noun".</summary>
    internal static string? Normalize(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "proper noun" or "proper-noun" or "proper_noun" => "name",
        "adjective" => "adj",
        "adverb" => "adv",
        "pronoun" => "pron",
        "determiner" => "det",
        "preposition" => "prep",
        "postposition" => "postp",
        "conjunction" => "conj",
        "numeral" => "num",
        "interjection" => "intj",
        var code => code
    };

    /// <summary>The display label of a part of speech.</summary>
    internal static string? Label(string? type) =>
        Types.FirstOrDefault(item => item.Code == Normalize(type)).Label ?? type;

    // Unknown legacy tags keep their grammar until the user picks a known type.
    /// <summary>True when the part of speech uses this kind of grammar information.</summary>
    internal static bool Allows(string? type, GrammarKind kind)
    {
        var match = Types.FirstOrDefault(item => item.Code == Normalize(type));
        return match.Code == null || kind == GrammarKind.None || (match.Kind & kind) != 0;
    }

    /// <summary>Which grammar kind an inflected form belongs to.</summary>
    internal static GrammarKind FormKind(DictionaryForm form)
    {
        if (form.Tags.Any(tag => tag is "verb" or "indicative" or "imperative" or "subjunctive" or
            "infinitive" or "participle" or "auxiliary" or "preterite" or "present" or "past" or "future"))
            return GrammarKind.Verbal;
        return form.Tags.Any(tag => tag is "comparative" or "superlative") ? GrammarKind.Degree : GrammarKind.None;
    }

    /// <summary>True for forms worth showing on a card (skips technical table entries).</summary>
    internal static bool IsDisplayForm(DictionaryForm form) =>
        !form.Tags.Any(tag => tag is "table-tags" or "inflection-template" or "class");

    /// <summary>The heading a form is shown under, for example "Present" or "Plural".</summary>
    internal static string Section(DictionaryForm form)
    {
        if (form.Tags.Contains("participle")) return "Participles";
        if (form.Tags.Any(tag => tag is "infinitive" or "auxiliary")) return "Infinitive and auxiliary";
        if (form.Tags.Contains("imperative")) return "Imperative";
        if (form.Tags.Contains("subjunctive")) return "Subjunctive";
        if (form.Tags.Contains("present")) return "Present";
        if (form.Tags.Any(tag => tag is "past" or "preterite")) return "Past";
        if (FormKind(form) == GrammarKind.Degree) return "Comparison";
        if (form.Tags.Contains("singular")) return "Singular";
        if (form.Tags.Contains("plural")) return "Plural";
        return "Other forms";
    }
}
