using VocaLens.Models;
using VocaLens.Services;

namespace VocaLens.ViewModels;

/// <summary>
/// One input box of the card editor. It remembers the value it started with,
/// so only changed fields are written back to the card.
/// </summary>
internal class EditField : BaseViewModel
{
    private readonly Func<Action?>? apply;
    private string? text;

    /// <summary>Creates a field without a card property behind it (for example the title).</summary>
    internal EditField(string label, string? text, string? language = null, bool isMultiline = false)
    {
        Label = label;
        this.text = OriginalText = text;
        Language = language;
        IsMultiline = isMultiline;
    }

    private EditField(string label, string? text, string? language, bool isMultiline, Func<EditField, Func<Action?>> createApply)
        : this(label, text, language, isMultiline) => apply = createApply(this);

    /// <summary>A field for one text property of the card.</summary>
    internal static EditField ForText(string label, Func<string?> read, Action<string?> write,
        string? language = null, bool isMultiline = false) =>
        new(label, read(), language, isMultiline, field => () =>
        {
            string? value = Clean(field.Text);
            if (value == Clean(field.OriginalText)) return null;
            string? previous = read();
            write(value);
            return () => write(previous);
        });

    /// <summary>A field for a list property of the card; one item per line.</summary>
    internal static EditField ForList(string label, Func<List<string>?> read, Action<List<string>> write) =>
        new(label, string.Join("\n", read() ?? []), null, true, field => () =>
        {
            if (Clean(field.Text) == Clean(field.OriginalText)) return null;
            var previous = read();
            write((field.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList());
            return () => write(previous!);
        });

    /// <summary>The caption above the input (not translated yet).</summary>
    public string Label { get; }

    /// <summary>Language of the text, for the writing direction. Null means the app language.</summary>
    internal string? Language { get; }

    /// <summary>True for a multi-line editor instead of a one-line entry.</summary>
    internal bool IsMultiline { get; }

    /// <summary>The value when the editor was opened.</summary>
    internal string? OriginalText { get; }

    /// <summary>The value in the input box.</summary>
    public string? Text
    {
        get => text;
        set
        {
            if (text == value) return;
            text = value;
            OnPropertyChanged(nameof(Text));
        }
    }

    /// <summary>
    /// Writes the value to the card when it changed. Returns an action that undoes the write, or null when nothing changed.
    /// </summary>
    internal Action? ApplyToCard() => apply?.Invoke();

    /// <summary>Trims a value; empty text becomes null.</summary>
    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A grammar field (article, plural, Präteritum…) that only fits some parts of speech.</summary>
internal sealed class GrammarField(EditField field, GrammarKind kind)
{
    /// <summary>The input of this field.</summary>
    internal EditField Field { get; } = field;

    /// <summary>Which parts of speech the field belongs to.</summary>
    internal GrammarKind Kind { get; } = kind;

    /// <summary>False when the field does not fit the chosen part of speech and is empty.</summary>
    internal bool IsShown { get; set; } = true;

    /// <summary>True when the field does not fit the chosen part of speech but still has a value.</summary>
    internal bool IsIncompatible { get; set; }
}

/// <summary>One example sentence with its translation in the editor.</summary>
internal sealed class ExampleFields(DictionaryExample? original, EditField text, EditField translation)
{
    /// <summary>The dictionary example it came from, or null for a simple or new example.</summary>
    internal DictionaryExample? Original { get; } = original;

    /// <summary>The example sentence.</summary>
    internal EditField Text { get; } = text;

    /// <summary>Its translation.</summary>
    internal EditField Translation { get; } = translation;
}

/// <summary>What happened when the user pressed Save in the card editor.</summary>
internal enum CardEditResult
{
    NothingChanged,
    Saved,
    SaveFailed
}

/// <summary>
/// State and rules of the card editor: all fields, which grammar fields fit the part of speech,
/// and saving with undo when the file could not be written.
/// </summary>
internal sealed class CardEditViewModel : BaseViewModel
{
    private readonly Func<bool> saveCard;
    private readonly List<(string? Code, string Label)> typeChoices;
    private readonly string? startType;
    private readonly List<DictionaryForm> savedForms;
    private readonly List<DictionaryForm> forms;
    private readonly string?[] formValues;
    private readonly List<ExampleFields> examples = [];
    private int selectedTypeIndex;

    /// <summary>Prepares every field from <paramref name="card"/>. <paramref name="saveCard"/> writes the card to disk.</summary>
    internal CardEditViewModel(Card card, Func<bool> saveCard)
    {
        Card = card;
        this.saveCard = saveCard;
        Title = new EditField("Word or phrase", card.CardTitle, card.SourceLanguage);
        Translation = EditField.ForText("Translation", () => card.Translation, value => card.Translation = value, card.TranslationLanguage);
        Definition = EditField.ForText("Definition", () => card.Definition, value => card.Definition = value,
            card.DefinitionLanguage ?? card.SourceLanguage, isMultiline: true);
        DefinitionTranslation = EditField.ForText("Definition translation", () => card.DefinitionTranslation,
            value => card.DefinitionTranslation = value, card.TranslationLanguage, isMultiline: true);
        foreach (var example in card.DictionaryExamples) AddExample(example, example.Text);
        foreach (string example in card.Examples) AddExample(null, example);
        if (examples.Count == 0) AddExample(null, null);

        string? existing = CardGrammar.Normalize(card.PartOfSpeech);
        startType = existing ?? (card.CardType == CardType.Phrase ? "phrase" : null);
        typeChoices = CardGrammar.Types.Select(item => (Code: (string?)item.Code, item.Label)).ToList();
        typeChoices.Insert(0, (null, "Unspecified"));
        if (existing != null && !typeChoices.Any(item => item.Code == existing)) typeChoices.Add((existing, card.PartOfSpeech!));
        selectedTypeIndex = typeChoices.FindIndex(item => item.Code == startType);

        GrammarFields =
        [
            new(EditField.ForText("Article", () => card.Article, value => card.Article = value, card.SourceLanguage), GrammarKind.Nominal),
            new(EditField.ForText("Plural", () => card.Plural, value => card.Plural = value, card.SourceLanguage), GrammarKind.Nominal),
            new(EditField.ForText("Genitive", () => card.Genitive, value => card.Genitive = value, card.SourceLanguage), GrammarKind.Nominal),
            new(EditField.ForText("Präteritum", () => card.Praeteritum, value => card.Praeteritum = value, card.SourceLanguage), GrammarKind.Verbal),
            new(EditField.ForText("Partizip II", () => card.PartizipII, value => card.PartizipII = value, card.SourceLanguage), GrammarKind.Verbal),
            new(EditField.ForText("Auxiliary", () => card.AuxiliaryVerb, value => card.AuxiliaryVerb = value, card.SourceLanguage), GrammarKind.Verbal)
        ];

        // Comparative and superlative are always offered so they can be added to adjectives.
        savedForms = card.DictionaryForms;
        forms = savedForms.ToList();
        foreach (string degree in new[] { "comparative", "superlative" })
            if (!forms.Any(form => form.Tags.Count == 1 && form.Tags[0] == degree))
                forms.Add(new DictionaryForm("", new[] { degree }));
        formValues = forms.Select(form => (string?)form.Text).ToArray();

        var grammar = new List<EditField>();
        if (!TitleIsVerbLemma(card)) grammar.Add(EditField.ForText("Lemma", () => card.Lemma, value => card.Lemma = value, card.SourceLanguage));
        grammar.Add(EditField.ForText("Level", () => card.LanguageLevel, value => card.LanguageLevel = value));
        grammar.Add(EditField.ForText("Pronunciation", () => card.Pronunciation, value => card.Pronunciation = value, card.SourceLanguage));
        grammar.Add(EditField.ForText("Hyphenation", () => card.Hyphenation, value => card.Hyphenation = value, card.SourceLanguage));
        grammar.Add(EditField.ForText("Grammar notes", () => card.GrammarNotes, value => card.GrammarNotes = value, isMultiline: true));
        grammar.Add(EditField.ForList("Grammar features", () => card.GrammarTags, value => card.GrammarTags = value));
        GrammarSection = grammar;

        var related = new List<EditField>();
        if (card.HasDictionaryRelations)
        {
            related.Add(EditField.ForList("Synonyms for this meaning", () => card.Synonyms, value => card.Synonyms = value));
            related.Add(EditField.ForList("Antonyms for this meaning", () => card.Antonyms, value => card.Antonyms = value));
        }
        related.Add(EditField.ForList("Synonyms", () => card.EntrySynonyms, value => card.EntrySynonyms = value));
        related.Add(EditField.ForList("Antonyms", () => card.EntryAntonyms, value => card.EntryAntonyms = value));
        related.Add(EditField.ForList("Related words", () => card.RelatedWords, value => card.RelatedWords = value));
        related.Add(EditField.ForList("Word family", () => card.WordFamily, value => card.WordFamily = value));
        related.Add(EditField.ForList("Prepositions", () => card.Prepositions, value => card.Prepositions = value));
        related.Add(EditField.ForText("Colloquial meaning", () => card.ColloquialMeaning, value => card.ColloquialMeaning = value,
            card.TranslationLanguage, isMultiline: true));
        related.Add(EditField.ForText("Etymology", () => card.Etymology, value => card.Etymology = value, isMultiline: true));
        RelatedSection = related;

        Title.PropertyChanged += (_, _) => Validate();
        foreach (var field in GrammarFields) field.Field.PropertyChanged += (_, _) => Validate();
        Validate();
    }

    /// <summary>The card being edited.</summary>
    internal Card Card { get; }

    /// <summary>Line under the page title, for example "Haus · DE → FA".</summary>
    internal string Subtitle => $"{Card.CardTitle}  ·  {Card.SourceLanguage.ToUpperInvariant()} → {Card.TranslationLanguage.ToUpperInvariant()}";

    /// <summary>The word or phrase. Changing it searches the dictionary again after saving.</summary>
    internal EditField Title { get; }

    internal EditField Translation { get; }
    internal EditField Definition { get; }
    internal EditField DefinitionTranslation { get; }

    /// <summary>Example sentences, including empty ones the user added.</summary>
    internal IReadOnlyList<ExampleFields> Examples => examples;

    /// <summary>Article, plural, genitive, Präteritum, Partizip II and auxiliary verb.</summary>
    internal IReadOnlyList<GrammarField> GrammarFields { get; }

    /// <summary>Fields of the folded "Grammar and spelling" section.</summary>
    internal IReadOnlyList<EditField> GrammarSection { get; }

    /// <summary>Fields of the folded "Related words and usage" section.</summary>
    internal IReadOnlyList<EditField> RelatedSection { get; }

    /// <summary>Names of the parts of speech for the picker (not translated yet).</summary>
    internal IEnumerable<string> PartOfSpeechNames => typeChoices.Select(item => item.Label);

    /// <summary>The chosen part of speech in the picker.</summary>
    internal int SelectedTypeIndex
    {
        get => selectedTypeIndex;
        set
        {
            if (selectedTypeIndex == value) return;
            selectedTypeIndex = value;
            OnPropertyChanged(nameof(SelectedTypeIndex));
            Validate();
        }
    }

    /// <summary>Number of inflected forms that do not fit the chosen part of speech but still have a value.</summary>
    internal int ConflictCount { get; private set; }

    /// <summary>True when some fields must be cleared before saving.</summary>
    internal bool ShowWarning { get; private set; }

    /// <summary>True when the card can be saved: it has a title and no conflicting fields.</summary>
    internal bool CanSave { get; private set; }

    /// <summary>True after the card was saved with changes.</summary>
    internal bool IsSaved { get; private set; }

    private string? SelectedType => selectedTypeIndex >= 0 ? typeChoices[selectedTypeIndex].Code : startType;

    /// <summary>Adds an example field pair and returns it.</summary>
    internal ExampleFields AddExample(DictionaryExample? original = null, string? text = null)
    {
        string translationLanguage = original?.TranslationLanguage ?? Card.TranslationLanguage;
        var example = new ExampleFields(original,
            new EditField($"{UiLanguage.Get("Example")} {examples.Count + 1}", text, original?.Language ?? Card.SourceLanguage, true),
            new EditField($"{UiLanguage.Get("Example translation")} · {translationLanguage.ToUpperInvariant()}",
                original?.Translation, translationLanguage, true));
        examples.Add(example);
        return example;
    }

    /// <summary>Caption of inflected form number <paramref name="index"/>, for example "plural · genitive".</summary>
    internal string FormLabel(int index)
    {
        string label = string.Join(" · ", forms[index].Tags.Where(tag => tag != "indicative").Distinct().Select(UiLanguage.Get));
        return label.Length == 0 ? "Inflected forms" : label;
    }

    /// <summary>The value of inflected form number <paramref name="index"/>.</summary>
    internal string? FormValue(int index) => formValues[index];

    /// <summary>Changes inflected form number <paramref name="index"/>.</summary>
    internal void SetFormValue(int index, string? value)
    {
        formValues[index] = value;
        Validate();
    }

    /// <summary>True when the form does not fit the chosen part of speech but has a value.</summary>
    internal bool IsConflictingForm(int index) => CardGrammar.IsDisplayForm(forms[index]) &&
        !CardGrammar.Allows(SelectedType, CardGrammar.FormKind(forms[index])) && EditField.Clean(formValues[index]) != null;

    /// <summary>Forms to show in the red "incompatible forms" box, with their section name.</summary>
    internal IEnumerable<(int Index, string Section)> ConflictingForms() =>
        DisplayedForms().Where(IsConflictingForm).Select(i => (i, CardGrammar.Section(forms[i])));

    /// <summary>Forms that fit the chosen part of speech, with their section name.</summary>
    internal IEnumerable<(int Index, string Section)> FittingForms() =>
        DisplayedForms().Where(i => (i < savedForms.Count || SelectedType is "adj" or "adv") &&
            CardGrammar.Allows(SelectedType, CardGrammar.FormKind(forms[i]))).Select(i => (i, CardGrammar.Section(forms[i])));

    /// <summary>Empties every form that does not fit the chosen part of speech.</summary>
    internal void ClearConflictingForms()
    {
        foreach (int i in Enumerable.Range(0, forms.Count).Where(IsConflictingForm)) formValues[i] = null;
        Validate();
    }

    /// <summary>True when an example has a translation but no sentence. Saving is refused then.</summary>
    internal bool HasTranslationWithoutExample =>
        examples.Any(example => EditField.Clean(example.Text.Text) == null && EditField.Clean(example.Translation.Text) != null);

    /// <summary>
    /// Writes every changed field to the card and saves it. When saving fails, every change is undone.
    /// </summary>
    internal CardEditResult Save()
    {
        bool wasEdited = Card.HasManualEdits;
        bool wasDictionaryMissing = Card.DictionaryEntryMissing;
        string? previousStatus = Card.GenerationStatus;
        string? editedTitle = EditField.Clean(Title.Text);
        bool titleChanged = editedTitle != null && editedTitle != EditField.Clean(Title.OriginalText);
        var undo = new List<Action>();
        if (titleChanged)
            undo.Add(Card.PrepareForTitleRetry(editedTitle!, editedTitle!.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word));
        foreach (var field in new[] { Translation, Definition }) AddUndo(undo, field.ApplyToCard());
        AddUndo(undo, ApplyExamples());
        foreach (var field in GrammarFields) AddUndo(undo, field.Field.ApplyToCard());
        AddUndo(undo, ApplyPartOfSpeech());
        AddUndo(undo, ApplyForms());
        AddUndo(undo, DefinitionTranslation.ApplyToCard());
        foreach (var field in GrammarSection.Concat(RelatedSection)) AddUndo(undo, field.ApplyToCard());
        if (undo.Count == 0) return CardEditResult.NothingChanged;

        Card.HasManualEdits = true;
        Card.GenerationStatus = titleChanged
            ? $"{UiLanguage.Get("Checking dictionary")}: {Card.CardTitle}"
            : UiLanguage.Get("Edited manually");
        if (!saveCard())
        {
            for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
            Card.HasManualEdits = wasEdited;
            Card.DictionaryEntryMissing = wasDictionaryMissing;
            Card.GenerationStatus = previousStatus;
            return CardEditResult.SaveFailed;
        }
        IsSaved = true;
        return CardEditResult.Saved;
    }

    private static void AddUndo(List<Action> undo, Action? action)
    {
        if (action != null) undo.Add(action);
    }

    private IEnumerable<int> DisplayedForms() =>
        Enumerable.Range(0, forms.Count).Where(i => CardGrammar.IsDisplayForm(forms[i]));

    // Decides which grammar fields are shown or marked red, and whether saving is allowed.
    private void Validate()
    {
        bool invalid = false;
        foreach (var field in GrammarFields)
        {
            bool fits = CardGrammar.Allows(SelectedType, field.Kind);
            field.IsIncompatible = !fits && EditField.Clean(field.Field.Text) != null;
            field.IsShown = fits || field.IsIncompatible;
            invalid |= field.IsIncompatible;
        }
        ConflictCount = Enumerable.Range(0, forms.Count).Count(IsConflictingForm);
        ShowWarning = invalid || ConflictCount > 0;
        CanSave = EditField.Clean(Title.Text) != null && !ShowWarning;
        OnPropertyChanged(nameof(CanSave));
    }

    private Action? ApplyPartOfSpeech()
    {
        if (SelectedType == startType) return null;
        string? before = Card.PartOfSpeech;
        Card.PartOfSpeech = SelectedType;
        return () => Card.PartOfSpeech = before;
    }

    private Action? ApplyForms()
    {
        if (!formValues.Where((value, i) => EditField.Clean(value) != EditField.Clean(forms[i].Text)).Any()) return null;
        Card.DictionaryForms = forms.Select((form, i) => EditField.Clean(formValues[i]) == EditField.Clean(form.Text)
                ? i < savedForms.Count ? form : null
                : EditField.Clean(formValues[i]) is { } text ? form with { Text = text } : null)
            .OfType<DictionaryForm>().ToList();
        return () => Card.DictionaryForms = savedForms;
    }

    // Splits the example fields into dictionary examples (with translation) and simple example sentences.
    private Action? ApplyExamples()
    {
        var structured = new List<DictionaryExample>();
        var simple = new List<string>();
        foreach (var example in examples)
        {
            if (EditField.Clean(example.Text.Text) is not { } text) continue;
            string? translation = EditField.Clean(example.Translation.Text);
            var original = example.Original;
            if (original == null && translation == null) simple.Add(text);
            else if (original == null)
                structured.Add(new(text, translation, Card.SourceLanguage, Card.TranslationLanguage));
            else if (text == EditField.Clean(original.Text) && translation == EditField.Clean(original.Translation)) structured.Add(original);
            else
                structured.Add(original with
                {
                    Text = text, Translation = translation,
                    TranslationLanguage = original.TranslationLanguage ?? Card.TranslationLanguage,
                    Reference = text == EditField.Clean(original.Text) ? original.Reference : null,
                    EnglishTranslation = (original.TranslationLanguage ?? Card.TranslationLanguage) == "en"
                        ? translation : text == EditField.Clean(original.Text) ? original.EnglishTranslation : null
                });
        }

        if (structured.SequenceEqual(Card.DictionaryExamples) && simple.SequenceEqual(Card.Examples)) return null;
        var previousStructured = Card.DictionaryExamples;
        var previousSimple = Card.Examples;
        Card.DictionaryExamples = structured;
        Card.Examples = simple;
        return () =>
        {
            Card.DictionaryExamples = previousStructured;
            Card.Examples = previousSimple;
        };
    }

    // For verbs the title already is the lemma, so the lemma field is not shown.
    private static bool TitleIsVerbLemma(Card card) => card.CardType == CardType.Word &&
        string.Equals(card.PartOfSpeech, "verb", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(card.Lemma);
}
