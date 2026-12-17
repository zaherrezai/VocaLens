using VocaLens.Models;
using VocaLens.Services;

namespace VocaLens.ViewModels;

/// <summary>How a text block on the back of a card looks. The view picks the font size for each kind.</summary>
internal enum DetailTextKind
{
    /// <summary>A normal detail line (17 pt).</summary>
    Detail,
    /// <summary>Definition text, can be right-to-left (16 pt).</summary>
    Lexical,
    /// <summary>An example sentence (17 pt).</summary>
    Example,
    /// <summary>The English translation of a dictionary example (16 pt).</summary>
    EnglishExample,
    /// <summary>The translation of an example sentence (16 pt), can be right-to-left.</summary>
    ExampleTranslation,
    /// <summary>Grammar notes (15 pt).</summary>
    Note,
    /// <summary>Text inside a folded section (15 pt).</summary>
    Folded
}

/// <summary>One block on the back of a card. The view turns each block into controls.</summary>
internal abstract record CardDetail;

/// <summary>A divider line and a section heading (not translated yet).</summary>
internal sealed record DetailHeading(string Title) : CardDetail;

/// <summary>
/// A block of text. For <see cref="DetailTextKind.Lexical"/> and <see cref="DetailTextKind.ExampleTranslation"/>
/// the <see cref="Language"/> decides the writing direction (Persian and Arabic are right-to-left).
/// </summary>
internal sealed record DetailText(string Text, DetailTextKind Kind, string? Language = null) : CardDetail;

/// <summary>A two-column table of label and value.</summary>
internal sealed record DetailTable(IReadOnlyList<(string Label, string Value)> Rows) : CardDetail;

/// <summary>
/// A titled group of word chips. When <see cref="RelatedTo"/> is set, a chip can open a new card for that word.
/// </summary>
internal sealed record DetailWords(string Title, IReadOnlyList<string> Words, Card? RelatedTo) : CardDetail;

/// <summary>A section that is folded until the user opens it.</summary>
internal sealed record DetailFolded(string Title, IReadOnlyList<CardDetail> Content) : CardDetail;

/// <summary>Inflected forms, shown page by page.</summary>
internal sealed record DetailForms(IReadOnlyList<DictionaryForm> Forms) : CardDetail;

/// <summary>German verb table: one row per person with present and past tense.</summary>
internal sealed record DetailConjugation(IReadOnlyList<(string Person, string Present, string Past)> Rows,
    IReadOnlyList<DictionaryForm> OtherForms) : CardDetail;

/// <summary>Builds the text and blocks of a card for the card viewer. It decides what is shown, not how.</summary>
internal static class CardDetails
{
    /// <summary>Part of speech as shown on the card, for example "Noun".</summary>
    internal static string PartOfSpeech(Card card) =>
        UiLanguage.Get(CardGrammar.Label(card.PartOfSpeech) ?? card.CardType.ToString());

    /// <summary>Part of speech and level, for example "Noun · B2".</summary>
    internal static string KindLine(Card card) =>
        string.Join(" · ", new[] { PartOfSpeech(card), card.LanguageLevel }.Where(text => !string.IsNullOrWhiteSpace(text)));

    /// <summary>The article to show in front of the title, or null when the title already starts with it.</summary>
    internal static string? FrontArticle(Card card)
    {
        string? article = CardGrammar.Allows(card.PartOfSpeech, GrammarKind.Nominal) ? card.Article : null;
        if (string.IsNullOrWhiteSpace(article) || card.CardTitle.StartsWith(article + " ", StringComparison.CurrentCultureIgnoreCase))
            return null;
        return article;
    }

    /// <summary>Name of a language, for example "Persian" for "fa".</summary>
    internal static string LanguageName(string code) => LanguageRegistry.Default.Find(code)?.Name ?? code;

    /// <summary>All blocks for the back of <paramref name="card"/>. <paramref name="foldersAndTags"/> is the last line.</summary>
    internal static List<CardDetail> Back(Card card, string foldersAndTags, bool canCreateRelatedCards)
    {
        var details = new List<CardDetail>();
        void AddDetail(string title, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            details.Add(new DetailHeading(title));
            details.Add(new DetailText(value, DetailTextKind.Detail));
        }
        void AddLexical(string title, string? text, string? language)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            details.Add(new DetailHeading(title));
            details.Add(new DetailText(text, DetailTextKind.Lexical, language));
        }
        void AddFolded(string title, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                details.Add(new DetailFolded(title, [new DetailText(value, DetailTextKind.Folded)]));
        }
        Card? related = canCreateRelatedCards ? card : null;

        if (!string.Equals(card.Lemma, card.CardTitle, StringComparison.OrdinalIgnoreCase))
            AddDetail("Lemma", card.Lemma);

        var grammarRows = new[] { ("Gender", FormatTags(card.GrammarTags.Where(IsGender))) }
            .Append(("Grammar features", FormatTags(card.GrammarTags.Where(tag => !IsGender(tag)))))
            .Where(item => !string.IsNullOrWhiteSpace(item.Item2)).ToArray();
        if (grammarRows.Length > 0 || !string.IsNullOrWhiteSpace(card.GrammarNotes))
        {
            details.Add(new DetailHeading("Grammar"));
            if (grammarRows.Length > 0)
                details.Add(new DetailTable(grammarRows.Select(item => (UiLanguage.Get(item.Item1), item.Item2)).ToList()));
            if (!string.IsNullOrWhiteSpace(card.GrammarNotes))
                details.Add(new DetailText(card.GrammarNotes, DetailTextKind.Note));
        }
        if (InflectedForms(card) is { } inflected)
            details.Add(new DetailFolded(CardGrammar.Normalize(card.PartOfSpeech) == "verb" ? "Full conjugation" : "Inflected forms", [inflected]));

        string definitionTitle = string.IsNullOrWhiteSpace(card.DefinitionLanguage) ? UiLanguage.Get("Definition")
            : $"{UiLanguage.Get("Definition")} · {card.DefinitionLanguage.ToUpperInvariant()}";
        AddLexical(definitionTitle, card.Definition, card.DefinitionLanguage);
        if (!string.Equals(card.Definition, card.DefinitionTranslation, StringComparison.Ordinal))
            AddLexical("Definition translation", card.DefinitionTranslation, card.TranslationLanguage);

        if (card.DictionaryExamples.Count > 0)
        {
            details.Add(new DetailHeading("Examples"));
            foreach (var example in card.DictionaryExamples.Take(card.HasManualEdits ? card.DictionaryExamples.Count : 3))
            {
                details.Add(new DetailText(example.Text, DetailTextKind.Example));
                if (!string.IsNullOrWhiteSpace(example.EnglishTranslation) &&
                    !string.Equals(example.Text, example.EnglishTranslation, StringComparison.Ordinal))
                    details.Add(new DetailText($"EN · {example.EnglishTranslation}", DetailTextKind.EnglishExample));
                if (!string.IsNullOrWhiteSpace(example.Translation) &&
                    (example.TranslationLanguage != "en" || (card.HasManualEdits &&
                        !string.Equals(example.EnglishTranslation, example.Translation, StringComparison.Ordinal))))
                    details.Add(new DetailText($"{example.TranslationLanguage?.ToUpperInvariant()} · {example.Translation}",
                        DetailTextKind.ExampleTranslation, example.TranslationLanguage));
            }
        }
        if (card.DictionaryExamples.Count == 0 || card.HasManualEdits)
            AddDetail("Examples", string.Join("\n", card.Examples));

        if (card.HasDictionaryRelations)
        {
            AddWords(details, "Synonyms", card.Synonyms, related);
            AddWords(details, "Antonyms", card.Antonyms, related);
        }
        var relatedWords = new List<CardDetail>();
        AddWords(relatedWords, "Synonyms", card.EntrySynonyms, related);
        AddWords(relatedWords, "Antonyms", card.EntryAntonyms, related);
        AddWords(relatedWords, "Related words", card.RelatedWords, null);
        AddWords(relatedWords, "Word family", card.WordFamily ?? [], null);
        if (relatedWords.Count > 0) details.Add(new DetailFolded("Related words", relatedWords));

        AddFolded("Pronunciation and spelling", string.Join("\n",
            new[] { card.Pronunciation, card.Hyphenation }.Where(line => !string.IsNullOrWhiteSpace(line))));
        AddFolded("Usage", string.Join("\n", new[]
        {
            card.Prepositions.Count == 0 ? "" : $"{UiLanguage.Get("Prepositions")} · {string.Join(", ", card.Prepositions)}",
            card.ColloquialMeaning
        }.Where(line => !string.IsNullOrWhiteSpace(line))));
        AddFolded("Etymology", card.Etymology ?? "");

        bool hasMeaning = !string.IsNullOrWhiteSpace(card.Translation);
        if (!hasMeaning || !card.HasLearningDetails)
            AddDetail(hasMeaning ? "Translation only" : "Draft",
                UiLanguage.Get(hasMeaning ? "No definition or examples are saved for this card." : "This card has no saved translation yet."));
        AddDetail("Source", $"{card.OriginalText} · {card.SourceLanguage.ToUpperInvariant()} → {card.TranslationLanguage.ToUpperInvariant()} · {card.CreatedAt:d}");
        AddDetail("Difficulty", card.DifficultyDisplay);
        AddFolded("Dictionary source", string.Join("\n", new[] { card.DictionarySourceUrl }.Concat(
            card.DictionaryExamples.Select(example => example.Reference)).Where(line => !string.IsNullOrWhiteSpace(line)).Distinct()));
        AddDetail("Categories and tags", foldersAndTags);
        return details;
    }

    /// <summary>Label and value of an inflected form, for example ("plural", "Häuser").</summary>
    internal static (string Label, string Value) FormRow(DictionaryForm form) => (FormatTags(form.Tags), form.Text);

    private static void AddWords(List<CardDetail> details, string title, IReadOnlyCollection<string> words, Card? relatedTo)
    {
        var filled = words.Where(word => !string.IsNullOrWhiteSpace(word)).Distinct().ToArray();
        if (filled.Length > 0) details.Add(new DetailWords(title, filled, relatedTo));
    }

    // German verbs get a person table; other words get the list of forms.
    private static CardDetail? InflectedForms(Card card)
    {
        var forms = card.DictionaryForms.Where(form => !string.IsNullOrWhiteSpace(form.Text) &&
            CardGrammar.IsDisplayForm(form) && CardGrammar.Allows(card.PartOfSpeech, CardGrammar.FormKind(form))).ToArray();
        if (forms.Length == 0) return null;
        if (card.SourceLanguage != "de" || CardGrammar.Normalize(card.PartOfSpeech) != "verb")
            return new DetailForms(forms);

        var pronouns = new[]
        {
            ("singular", "first-person", "ich"), ("singular", "second-person", "du"),
            ("singular", "third-person", "er/sie/es"), ("plural", "first-person", "wir"),
            ("plural", "second-person", "ihr"), ("plural", "third-person", "sie/Sie")
        };
        var summarized = new HashSet<DictionaryForm>();
        string Cell(string number, string person, string tense)
        {
            var variants = forms.Where(form =>
                form.Tags.Contains(number) && form.Tags.Contains(person) &&
                !form.Tags.Any(tag => tag is "subjunctive" or "subjunctive-i" or "subjunctive-ii" or
                    "imperative" or "participle" or "infinitive" or "auxiliary") &&
                (form.Tags.Contains(tense) || tense == "preterite" && form.Tags.Contains("past")))
                .GroupBy(form => form.Text).ToArray();
            var visible = variants.Take(3).ToArray();
            foreach (var group in visible) summarized.UnionWith(group);
            string text = string.Join(" / ", visible.Select(group => group.Key));
            return variants.Length > visible.Length ? $"{text}  +{variants.Length - visible.Length}" : text;
        }

        var rows = pronouns.Select(p => (Person: p.Item3, Present: Cell(p.Item1, p.Item2, "present"),
                Past: Cell(p.Item1, p.Item2, "preterite")))
            .Where(row => row.Present.Length > 0 || row.Past.Length > 0).ToArray();
        if (rows.Length == 0) return new DetailForms(forms);
        return new DetailConjugation(rows, forms.Where(form => !summarized.Contains(form)).ToArray());
    }

    private static bool IsGender(string tag) => tag is "masculine" or "feminine" or "neuter" or "common-gender";

    private static string FormatTags(IEnumerable<string> tags) =>
        string.Join(", ", tags.Where(tag => !string.IsNullOrWhiteSpace(tag)).Distinct().Select(UiLanguage.Get));
}
