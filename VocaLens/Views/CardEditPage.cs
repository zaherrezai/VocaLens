using VocaLens.Models;
using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

internal sealed class CardEditPage : ContentPage
{
    private readonly List<Func<Action?>> changes = [];
    private readonly VerticalStackLayout fields = new() { Spacing = 12 };
    private readonly List<(DictionaryExample? Original, Editor Text, Editor Translation)> exampleFields = [];
    private readonly CardDraft card;
    private readonly Func<bool> saveCard;
    private readonly Button save;
    private readonly Button cancel;
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing;
    internal bool Saved { get; private set; }
    internal Task<bool> Completion => completion.Task;

    internal CardEditPage(CardDraft card, Func<bool> saveCard)
    {
        this.card = card;
        this.saveCard = saveCard;
        save = new Button { Text = UiLanguage.Get("Save"), TextColor = Colors.White };
        save.SetDynamicResource(BackgroundColorProperty, "ThemePrimary");
        cancel = SecondaryButton(UiLanguage.Get("Cancel"));
        Title = UiLanguage.Get("Edit card");
        SetDynamicResource(FlowDirectionProperty, "UiFlow");
        SetDynamicResource(BackgroundColorProperty, "ThemeCanvas");

        string originalTitle = card.CardTitle;
        bool titleUsesLemma = UsesLemma(card);
        var title = new Entry { Text = originalTitle, FlowDirection = Direction(card.SourceLanguage) };
        AddField(fields, "Word or phrase", title);

        AddText(fields, "Translation", () => card.Translation, value => card.Translation = value, card.TranslationLanguage);
        AddText(fields, "Definition", () => card.Definition, value => card.Definition = value,
            card.DefinitionLanguage ?? card.SourceLanguage, multiline: true);

        var examples = new VerticalStackLayout { Spacing = 12 };
        fields.Add(examples);
        foreach (var example in card.DictionaryExamples) AddExample(examples, example, example.Text);
        foreach (string example in card.Examples) AddExample(examples, null, example);
        if (exampleFields.Count == 0) AddExample(examples, null, null);
        var addExample = SecondaryButton(UiLanguage.Get("Add example"));
        addExample.HorizontalOptions = LayoutOptions.Start;
        addExample.Clicked += (_, _) => AddExample(examples, null, null).Focus();
        fields.Add(addExample);
        changes.Add(ApplyExamples);
        AddGrammarFields(title);

        AddText(fields, "Definition translation", () => card.DefinitionTranslation,
            value => card.DefinitionTranslation = value, card.TranslationLanguage, multiline: true);
        AddSection(fields, "Grammar and spelling", grammar =>
        {
            if (!titleUsesLemma) AddText(grammar, "Lemma", () => card.Lemma, value => card.Lemma = value, card.SourceLanguage);
            AddText(grammar, "Level", () => card.LanguageLevel, value => card.LanguageLevel = value);
            AddText(grammar, "Pronunciation", () => card.Pronunciation, value => card.Pronunciation = value, card.SourceLanguage);
            AddText(grammar, "Hyphenation", () => card.Hyphenation, value => card.Hyphenation = value, card.SourceLanguage);
            AddText(grammar, "Grammar notes", () => card.GrammarNotes, value => card.GrammarNotes = value, multiline: true);
            AddList(grammar, "Grammar features", () => card.GrammarTags, value => card.GrammarTags = value);
        });

        AddSection(fields, "Related words and usage", related =>
        {
            if (card.HasDictionaryRelations)
            {
                AddList(related, "Synonyms for this meaning", () => card.Synonyms, value => card.Synonyms = value);
                AddList(related, "Antonyms for this meaning", () => card.Antonyms, value => card.Antonyms = value);
            }
            AddList(related, "Synonyms", () => card.EntrySynonyms, value => card.EntrySynonyms = value);
            AddList(related, "Antonyms", () => card.EntryAntonyms, value => card.EntryAntonyms = value);
            AddList(related, "Related words", () => card.RelatedWords, value => card.RelatedWords = value);
            AddList(related, "Word family", () => card.WordFamily, value => card.WordFamily = value);
            AddList(related, "Prepositions", () => card.Prepositions, value => card.Prepositions = value);
            AddText(related, "Colloquial meaning", () => card.ColloquialMeaning, value => card.ColloquialMeaning = value,
                card.TranslationLanguage, multiline: true);
            AddText(related, "Etymology", () => card.Etymology, value => card.Etymology = value, multiline: true);
        });

        cancel.Clicked += async (_, _) => await CloseAsync();
        save.Clicked += async (_, _) =>
        {
            if (closing || !save.IsEnabled) return;
            if (exampleFields.Any(field => Clean(field.Text.Text) == null && Clean(field.Translation.Text) != null))
            {
                await DisplayAlertAsync(Title, UiLanguage.Get("Enter the example text before adding its translation."), "OK");
                return;
            }
            bool wasEdited = card.HasManualEdits;
            bool wasDictionaryMissing = card.DictionaryEntryMissing;
            string? previousStatus = card.GenerationStatus;
            string? editedTitle = Clean(title.Text);
            bool titleChanged = editedTitle != Clean(originalTitle) && editedTitle != null;
            var undo = new List<Action>();
            if (titleChanged)
                undo.Add(card.PrepareForTitleRetry(editedTitle!, editedTitle!.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word));
            undo.AddRange(changes.Select(change => change()).OfType<Action>());
            if (undo.Count > 0)
            {
                card.HasManualEdits = true;
                card.GenerationStatus = titleChanged
                    ? $"{UiLanguage.Get("Checking dictionary")}: {card.CardTitle}"
                    : UiLanguage.Get("Edited manually");
                if (!saveCard())
                {
                    for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
                    card.HasManualEdits = wasEdited;
                    card.DictionaryEntryMissing = wasDictionaryMissing;
                    card.GenerationStatus = previousStatus;
                    await DisplayAlertAsync(Title, UiLanguage.Get("Could not save cards on this device."), "OK");
                    return;
                }
                Saved = true;
            }
            await CloseAsync();
        };

        var header = new VerticalStackLayout { Spacing = 4 };
        header.Add(new Label { Text = Title, FontSize = 26, FontAttributes = FontAttributes.Bold });
        header.Add(new Label { Text = $"{card.CardTitle}  ·  {card.SourceLanguage.ToUpperInvariant()} → {card.TranslationLanguage.ToUpperInvariant()}",
            FlowDirection = Direction(card.SourceLanguage) });
        var footer = new HorizontalStackLayout { Spacing = 10, HorizontalOptions = LayoutOptions.End };
        footer.Add(cancel);
        footer.Add(save);

        var body = new Grid { Padding = 18, RowSpacing = 14, MaximumWidthRequest = 560,
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        body.Add(header);
        body.Add(new ScrollView { Content = fields }, 0, 1);
        body.Add(footer, 0, 2);
        Content = body;
    }


    private void AddGrammarFields(Entry title)
    {
        string? existing = CardGrammar.Normalize(card.PartOfSpeech);
        string? defaultType = existing ?? (card.CardType == CardType.Phrase ? "phrase" : null);
        var choices = CardGrammar.Types.Select(item => (Code: (string?)item.Code, item.Label)).ToList();
        choices.Insert(0, (null, "Unspecified"));
        if (existing != null && !choices.Any(item => item.Code == existing))
            choices.Add((existing, card.PartOfSpeech!));
        var type = new Picker { ItemsSource = choices.Select(item => UiLanguage.Get(item.Label)).ToArray() };
        type.SelectedIndex = choices.FindIndex(item => item.Code == defaultType);
        fields.Add(new Label { Text = UiLanguage.Get("Part of speech"), FontAttributes = FontAttributes.Bold, FontSize = 14 });
        SemanticProperties.SetDescription(type, UiLanguage.Get("Part of speech"));
        fields.Add(type);

        var warning = new Label { Text = UiLanguage.Get("Clear the highlighted fields before saving."), IsVisible = false };
        warning.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#A2263C"), Color.FromArgb("#FF9BAA"));
        fields.Add(warning);
        var typedFields = new List<(Border Frame, InputView Input, GrammarKind Kind)>();
        void AddTyped(string label, GrammarKind kind, Func<string?> read, Action<string?> write)
        {
            var row = new VerticalStackLayout { Spacing = 4 };
            var input = new Entry { Text = read(), FlowDirection = Direction(card.SourceLanguage) };
            AddField(row, label, input);
            var border = new Border { Content = row, Padding = 5, StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 } };
            typedFields.Add((border, input, kind));
            fields.Add(border);
            Track(input, read(), write, read);
        }

        AddTyped("Article", GrammarKind.Nominal, () => card.Article, value => card.Article = value);
        AddTyped("Plural", GrammarKind.Nominal, () => card.Plural, value => card.Plural = value);
        AddTyped("Genitive", GrammarKind.Nominal, () => card.Genitive, value => card.Genitive = value);
        AddTyped("Präteritum", GrammarKind.Verbal, () => card.Praeteritum, value => card.Praeteritum = value);
        AddTyped("Partizip II", GrammarKind.Verbal, () => card.PartizipII, value => card.PartizipII = value);
        AddTyped("Auxiliary", GrammarKind.Verbal, () => card.AuxiliaryVerb, value => card.AuxiliaryVerb = value);

        string? SelectedType() => type.SelectedIndex >= 0 ? choices[type.SelectedIndex].Code : defaultType;
        var savedForms = card.DictionaryForms;
        var forms = savedForms.ToList();
        foreach (string degree in new[] { "comparative", "superlative" })
            if (!forms.Any(form => form.Tags.Count == 1 && form.Tags[0] == degree))
                forms.Add(new DictionaryForm("", new[] { degree }));
        var values = forms.Select(form => (string?)form.Text).ToArray();
        bool Conflict(int i) => CardGrammar.IsDisplayForm(forms[i]) &&
            !CardGrammar.Allows(SelectedType(), CardGrammar.FormKind(forms[i])) && Clean(values[i]) != null;

        var formWarning = new Label { FontAttributes = FontAttributes.Bold };
        var showConflicts = SecondaryButton(UiLanguage.Get("Clear incompatible forms"));
        var conflicts = new Border { Padding = 8, Stroke = new SolidColorBrush(Color.FromArgb("#C7435B")),
            StrokeThickness = 2, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 },
            Content = new VerticalStackLayout { Spacing = 6, Children = { formWarning, showConflicts } }, IsVisible = false };
        fields.Add(conflicts);

        void RefreshValidation()
        {
            bool invalid = false;
            foreach (var (frame, input, kind) in typedFields)
            {
                bool applies = CardGrammar.Allows(SelectedType(), kind);
                bool incompatible = !applies && Clean(input.Text) != null;
                frame.IsVisible = applies || incompatible;
                frame.StrokeThickness = incompatible ? 2 : 0;
                frame.Stroke = new SolidColorBrush(incompatible ? Color.FromArgb("#C7435B") : Colors.Transparent);
                invalid |= incompatible;
            }
            int conflictCount = Enumerable.Range(0, forms.Count).Count(Conflict);
            formWarning.Text = $"{UiLanguage.Get("Incompatible forms")} ({conflictCount})";
            conflicts.IsVisible = conflictCount > 0;
            warning.IsVisible = invalid || conflictCount > 0;
            save.IsEnabled = Clean(title.Text) != null && !warning.IsVisible;
        }

        CardFormPager CreatePager(bool incompatible) => new(i =>
        {
            var input = new Entry { Text = values[i], FlowDirection = Direction(card.SourceLanguage) };
            var row = new VerticalStackLayout();
            string label = string.Join(" · ", forms[i].Tags.Where(tag => tag != "indicative").Distinct().Select(UiLanguage.Get));
            AddField(row, label.Length == 0 ? "Inflected forms" : label, input);
            var frame = new Border { Padding = 4, Content = row, StrokeThickness = incompatible ? 1 : 0,
                Stroke = new SolidColorBrush(Color.FromArgb("#C7435B")) };
            input.TextChanged += (_, _) =>
            {
                values[i] = input.Text;
                if (incompatible) frame.StrokeThickness = Conflict(i) ? 1 : 0;
                RefreshValidation();
            };
            return frame;
        });

        var incompatibleForms = CreatePager(true);
        ((VerticalStackLayout)conflicts.Content).Insert(1, incompatibleForms);
        var compatibleForms = CreatePager(false);
        var formsSection = AddSection(fields, "Inflected forms", group => group.Add(compatibleForms));

        void RefreshForms()
        {
            var indexes = Enumerable.Range(0, forms.Count).Where(i => CardGrammar.IsDisplayForm(forms[i])).ToArray();
            incompatibleForms.SetForms(indexes.Where(Conflict).Select(i => (i, CardGrammar.Section(forms[i]))));
            var compatible = indexes.Where(i => (i < savedForms.Count || SelectedType() is "adj" or "adv") &&
                CardGrammar.Allows(SelectedType(), CardGrammar.FormKind(forms[i]))).ToArray();
            compatibleForms.SetForms(compatible.Select(i => (i, CardGrammar.Section(forms[i]))));
            formsSection.IsVisible = compatible.Length > 0;
            RefreshValidation();
        }

        showConflicts.Clicked += (_, _) =>
        {
            foreach (int i in Enumerable.Range(0, forms.Count).Where(Conflict)) values[i] = null;
            RefreshForms();
        };
        type.SelectedIndexChanged += (_, _) => RefreshForms();
        title.TextChanged += (_, _) => RefreshValidation();
        foreach (var (_, input, _) in typedFields) input.TextChanged += (_, _) => RefreshValidation();
        RefreshForms();

        changes.Add(() =>
        {
            if (SelectedType() == defaultType) return null;
            string? before = card.PartOfSpeech;
            card.PartOfSpeech = SelectedType();
            return () => card.PartOfSpeech = before;
        });
        changes.Add(() =>
        {
            if (!values.Where((value, i) => Clean(value) != Clean(forms[i].Text)).Any()) return null;
            card.DictionaryForms = forms.Select((form, i) => Clean(values[i]) == Clean(form.Text)
                    ? i < savedForms.Count ? form : null
                    : Clean(values[i]) is { } text ? form with { Text = text } : null)
                .OfType<DictionaryForm>().ToList();
            return () => card.DictionaryForms = savedForms;
        });
    }

    private async Task CloseAsync()
    {
        if (closing) return;
        closing = true;
        await Navigation.PopModalAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        completion.TrySetResult(Saved);
    }

    private static bool UsesLemma(CardDraft card) => card.CardType == CardType.Word &&
        string.Equals(card.PartOfSpeech, "verb", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(card.Lemma);

    private static Button SecondaryButton(string text)
    {
        var button = new Button { Text = text, BorderWidth = 1, CornerRadius = 12, Padding = new Thickness(12, 4) };
        button.SetDynamicResource(BackgroundColorProperty, "ThemeSurface");
        button.SetDynamicResource(Button.TextColorProperty, "ThemeAccent");
        button.SetAppThemeColor(Button.BorderColorProperty, Color.FromArgb("#CFC2EB"), Color.FromArgb("#74648F"));
        return button;
    }

    private static FlowDirection Direction(string? language) =>
        language == null ? FlowDirection.MatchParent :
        LanguageRegistry.Default.Find(language)?.RightToLeft == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void AddField(VerticalStackLayout group, string label, InputView input)
    {
        var row = new VerticalStackLayout { Spacing = 4 };
        string caption = UiLanguage.Get(label);
        row.Add(new Label { Text = caption, FontAttributes = FontAttributes.Bold, FontSize = 14 });
        SemanticProperties.SetDescription(input, caption);
        input.SetDynamicResource(BackgroundColorProperty, "ThemeSurface");
        row.Add(input);
        group.Add(row);
    }

    private static VerticalStackLayout AddSection(VerticalStackLayout group, string title, Action<VerticalStackLayout> populate)
    {
        var content = new VerticalStackLayout { IsVisible = false, Spacing = 12 };
        string heading = UiLanguage.Get(title);
        var toggle = SecondaryButton($"{heading}  ⌄");
        toggle.HorizontalOptions = LayoutOptions.Fill;
        bool populated = false;
        toggle.Clicked += (_, _) =>
        {
            if (!populated)
            {
                populate(content);
                populated = true;
            }
            content.IsVisible = !content.IsVisible;
            toggle.Text = $"{heading}  {(content.IsVisible ? "⌃" : "⌄")}";
        };
        var section = new VerticalStackLayout { Spacing = 8, Children = { toggle, content } };
        group.Add(section);
        return section;
    }

    private void Track(InputView input, string? baseline, Action<string?> write, Func<string?> read)
    {
        changes.Add(() =>
        {
            string? value = Clean(input.Text);
            if (value == Clean(baseline)) return null;
            string? previous = read();
            write(value);
            return () => write(previous);
        });
    }

    private void AddText(VerticalStackLayout group, string label, Func<string?> read, Action<string?> write,
        string? language = null, bool multiline = false)
    {
        string? baseline = read();
        InputView input = multiline ? new Editor { AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 64 } :
            new Entry { MinimumHeightRequest = 38 };
        input.Text = baseline;
        input.FlowDirection = Direction(language);
        AddField(group, label, input);
        Track(input, baseline, write, read);
    }

    private void AddList(VerticalStackLayout group, string label, Func<List<string>?> read, Action<List<string>> write)
    {
        string baseline = string.Join("\n", read() ?? []);
        var input = new Editor { Text = baseline, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 64 };
        AddField(group, label, input);
        changes.Add(() =>
        {
            if (Clean(input.Text) == Clean(baseline)) return null;
            var previous = read();
            write((input.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList());
            return () => write(previous!);
        });
    }

    private Editor AddExample(VerticalStackLayout group, DictionaryExample? original, string? text)
    {
        string translationLanguage = original?.TranslationLanguage ?? card.TranslationLanguage;
        var source = new Editor { Text = text, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 58,
            FlowDirection = Direction(original?.Language ?? card.SourceLanguage) };
        var translation = new Editor { Text = original?.Translation, AutoSize = EditorAutoSizeOption.TextChanges,
            MinimumHeightRequest = 46, FlowDirection = Direction(translationLanguage) };
        string label = $"{UiLanguage.Get("Example")} {exampleFields.Count + 1}";
        AddField(group, label, source);
        AddField(group, $"{UiLanguage.Get("Example translation")} · {translationLanguage.ToUpperInvariant()}", translation);
        exampleFields.Add((original, source, translation));
        return source;
    }

    private Action? ApplyExamples()
    {
        var structured = new List<DictionaryExample>();
        var simple = new List<string>();
        foreach (var (original, source, translated) in exampleFields)
        {
            if (Clean(source.Text) is not { } text) continue;
            string? translation = Clean(translated.Text);
            if (original == null && translation == null) simple.Add(text);
            else if (original == null)
                structured.Add(new(text, translation, card.SourceLanguage, card.TranslationLanguage));
            else if (text == Clean(original.Text) && translation == Clean(original.Translation)) structured.Add(original);
            else
                structured.Add(original with
                {
                    Text = text, Translation = translation,
                    TranslationLanguage = original.TranslationLanguage ?? card.TranslationLanguage,
                    Reference = text == Clean(original.Text) ? original.Reference : null,
                    EnglishTranslation = (original.TranslationLanguage ?? card.TranslationLanguage) == "en"
                        ? translation : text == Clean(original.Text) ? original.EnglishTranslation : null
                });
        }

        if (structured.SequenceEqual(card.DictionaryExamples) && simple.SequenceEqual(card.Examples)) return null;
        var previousStructured = card.DictionaryExamples;
        var previousSimple = card.Examples;
        card.DictionaryExamples = structured;
        card.Examples = simple;
        return () =>
        {
            card.DictionaryExamples = previousStructured;
            card.Examples = previousSimple;
        };
    }
}
