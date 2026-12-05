namespace VocaLens.Models;

[Flags]
internal enum GrammarKind { None = 0, Nominal = 1, Verbal = 2, Degree = 4, Any = Nominal | Verbal | Degree }

internal static class CardGrammar
{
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

    internal static string? Label(string? type) =>
        Types.FirstOrDefault(item => item.Code == Normalize(type)).Label ?? type;

    // Unknown legacy tags keep their grammar until the user picks a known type.
    internal static bool Allows(string? type, GrammarKind kind)
    {
        var match = Types.FirstOrDefault(item => item.Code == Normalize(type));
        return match.Code == null || kind == GrammarKind.None || (match.Kind & kind) != 0;
    }

    internal static GrammarKind FormKind(DictionaryForm form)
    {
        if (form.Tags.Any(tag => tag is "verb" or "indicative" or "imperative" or "subjunctive" or
            "infinitive" or "participle" or "auxiliary" or "preterite" or "present" or "past" or "future"))
            return GrammarKind.Verbal;
        return form.Tags.Any(tag => tag is "comparative" or "superlative") ? GrammarKind.Degree : GrammarKind.None;
    }

    internal static bool IsDisplayForm(DictionaryForm form) =>
        !form.Tags.Any(tag => tag is "table-tags" or "inflection-template" or "class");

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
