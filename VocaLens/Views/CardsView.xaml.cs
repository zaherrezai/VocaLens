using VocaLens.Services;
using VocaLens.ViewModels;
using VocaLens.Models;
using VocaLens.Services.Dictionaries;

namespace VocaLens.Views;

public partial class CardsView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly List<CardDraft> cards;
    private readonly CardDraft[][]? folderVariants;
    private int index;
    private bool flipped;
    private readonly bool practice;
    private readonly string? folder;
    private readonly HashSet<Guid> reviewed = [];

    internal CardsView(ScannerViewModel model, IEnumerable<CardDraft> deck, bool practice = false, string? folder = null)
        : this(model, deck, practice, folder, 0, null)
    {
    }

    internal CardsView(ScannerViewModel model, CardDraft[][] deck, int startIndex, string? folder)
        : this(model, deck.Select(CardIdentity.Best), false, folder, startIndex, deck)
    {
    }

    private CardsView(ScannerViewModel model, IEnumerable<CardDraft> deck, bool practice, string? folder,
        int startIndex, CardDraft[][]? folderVariants)
    {
        this.model = model;
        this.practice = practice;
        this.folder = folder;
        this.folderVariants = folderVariants;
        cards = deck.ToList();
        index = startIndex;
        InitializeComponent();
        PageHeader.Attach(this, model);
        Render();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = CompleteCurrentCardAsync();
    }

    private readonly HashSet<Guid> completedOnOpen = [];

    private async Task CompleteCurrentCardAsync()
    {
        var card = cards.ElementAtOrDefault(index);
        if (practice || card == null || !card.NeedsEnrichment || !completedOnOpen.Add(card.Id)) return;
        try
        {
            if (!await model.CompleteSavedCardAsync(card))
                completedOnOpen.Remove(card.Id);
            else if (ReferenceEquals(card, cards.ElementAtOrDefault(index)))
                Render();
            else
                _ = CompleteCurrentCardAsync();
        }
        catch (Exception ex)
        {
            completedOnOpen.Remove(card.Id);
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private void Render() // Displays the current face
    {
        speech?.Cancel();
        var card = cards.ElementAtOrDefault(index);
        BindingContext = card;
        Empty.IsVisible = card == null;
        Front.IsVisible = card != null && !flipped;
        Back.IsVisible = card != null && flipped;
        Counter.Text = card == null ? "0 cards" : $"{index + 1} / {cards.Count}";
        Prev.IsEnabled = index > 0;
        Next.IsEnabled = index + 1 < cards.Count;
        VariantLanguage.IsVisible = folderVariants?.ElementAtOrDefault(index) is { Length: > 1 };
        Flip.IsEnabled = Heart.IsEnabled = Priority.IsEnabled = card != null;
        Ribbon.IsVisible = card != null && !flipped && card.IsFavorite;
        if (card == null) return;
        if (VariantLanguage.IsVisible)
            VariantLanguage.Text = TranslationLanguageName(card);
        FrontTitle.Text = BackTitle.Text = card.CardTitle;
        Sound.IsVisible = !string.IsNullOrWhiteSpace(card.Pronunciation);
        bool hasMeaning = !string.IsNullOrWhiteSpace(card.Translation);
        Meaning.Text = hasMeaning ? card.Translation : UiLanguage.Get("Translation pending");
        Meaning.FontSize = hasMeaning ? 26 : 16;
        Meaning.FlowDirection = hasMeaning && card.TranslationLanguage is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Heart.Text = card.IsFavorite ? "♥" : "♡";
        Priority.Text = card.IsUrgent ? "★" : "☆";
        SemanticProperties.SetHint(Priority, UiLanguage.Get(card.IsUrgent ? "Remove priority" : "Mark for priority review"));
        Kind.Text = string.Join(" · ", new[] { PartOfSpeech(card), card.LanguageLevel }.Where(s => !string.IsNullOrWhiteSpace(s)));
        DetailKind.Text = Kind.Text;
        Details.Clear();
        if (!flipped) return;
        if (!string.Equals(card.Lemma, card.CardTitle, StringComparison.OrdinalIgnoreCase))
            AddDetail("Lemma", card.Lemma);
        var grammar = new[] { ("Article", card.Article), ("Plural", card.Plural), ("Genitive", card.Genitive),
            ("Präteritum", card.Praeteritum), ("Partizip II", card.PartizipII), ("Auxiliary", card.AuxiliaryVerb),
            ("Comparative", card.DictionaryForms.FirstOrDefault(form => form.Tags is ["comparative"])?.Text),
            ("Superlative", card.DictionaryForms.FirstOrDefault(form => form.Tags is ["superlative"])?.Text) };
        var grammarRows = grammar.Append(("Gender", FormatTags(card.GrammarTags.Where(IsGender))))
            .Append(("Grammar features", FormatTags(card.GrammarTags.Where(tag => !IsGender(tag)))))
            .Where(item => !string.IsNullOrWhiteSpace(item.Item2)).ToArray();
        if (grammarRows.Length > 0 || !string.IsNullOrWhiteSpace(card.GrammarNotes))
        {
            AddHeading("Grammar");
            if (grammarRows.Length > 0)
                Details.Add(BuildTwoColumnTable(grammarRows.Select(item => (UiLanguage.Get(item.Item1), item.Item2!))));
            if (!string.IsNullOrWhiteSpace(card.GrammarNotes))
                Details.Add(new Label { Text = card.GrammarNotes, FontSize = 15 });
        }
        if (BuildInflectionView(card) is { } inflected)
            AddExpandable(card.PartOfSpeech == "verb" ? "Full conjugation" : "Inflected forms", inflected);
        string definitionTitle = string.IsNullOrWhiteSpace(card.DefinitionLanguage) ? UiLanguage.Get("Definition")
            : $"{UiLanguage.Get("Definition")} · {card.DefinitionLanguage.ToUpperInvariant()}";
        AddDetail(definitionTitle, card.Definition);
        if (!string.Equals(card.Definition, card.DefinitionTranslation, StringComparison.Ordinal))
            AddDetail("Definition translation", card.DefinitionTranslation);
        if (card.DictionaryExamples.Count > 0)
        {
            AddHeading("Examples");
            foreach (var example in card.DictionaryExamples.Take(3))
            {
                Details.Add(new Label { Text = example.Text, FontSize = 17 });
                if (!string.IsNullOrWhiteSpace(example.EnglishTranslation) &&
                    !string.Equals(example.Text, example.EnglishTranslation, StringComparison.Ordinal))
                    Details.Add(new Label { Text = $"EN · {example.EnglishTranslation}", FontSize = 15 });
                if (!string.IsNullOrWhiteSpace(example.Translation) &&
                    example.TranslationLanguage != "en")
                    Details.Add(new Label { Text = $"{example.TranslationLanguage?.ToUpperInvariant()} · {example.Translation}", FontSize = 15,
                        FlowDirection = example.TranslationLanguage is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight });
            }
        }
        else AddDetail("Examples", string.Join("\n", card.Examples));
        if (card.HasDictionaryRelations)
        {
            if (card.Synonyms.Count > 0) AddRelatedGroup(Details, "Synonyms", card.Synonyms, card);
            if (card.Antonyms.Count > 0) AddRelatedGroup(Details, "Antonyms", card.Antonyms, card);
        }
        var related = new VerticalStackLayout { Spacing = 10 };
        foreach (var (label, words) in new (string, IReadOnlyCollection<string>)[]
        {
            ("Synonyms", card.EntrySynonyms), ("Antonyms", card.EntryAntonyms),
            ("Related words", card.RelatedWords), ("Word family", card.WordFamily ?? [])
        })
            if (words.Count > 0) AddRelatedGroup(related, label, words,
                label is "Synonyms" or "Antonyms" ? card : null);
        if (related.Count > 0) AddExpandable("Related words", related);
        AddExpandable("Pronunciation and spelling", string.Join("\n",
            new[] { card.Pronunciation, card.Hyphenation }.Where(line => !string.IsNullOrWhiteSpace(line))));
        AddExpandable("Usage", string.Join("\n", new[]
        {
            Terms("Prepositions", card.Prepositions), card.ColloquialMeaning
        }.Where(line => !string.IsNullOrWhiteSpace(line))));
        AddExpandable("Etymology", card.Etymology ?? "");
        if (!hasMeaning || !card.HasLearningDetails)
        {
            AddDetail(hasMeaning ? "Translation only" : "Draft",
                UiLanguage.Get(hasMeaning ? "No definition or examples are saved for this card." : "This card has no saved translation yet."));
        }
        AddDetail("Source", $"{card.OriginalText} · {card.SourceLanguage.ToUpperInvariant()} → {card.TranslationLanguage.ToUpperInvariant()} · {card.CreatedAt:d}");
        AddDetail("Difficulty", card.DifficultyDisplay);
        AddExpandable("Dictionary source", string.Join("\n", new[] { card.DictionarySourceUrl }.Concat(
            card.DictionaryExamples.Select(example => example.Reference)).Where(line => !string.IsNullOrWhiteSpace(line)).Distinct()));
        AddDetail("Categories and tags", string.Join(", ", card.Categories.Concat(card.Tags)));
    }

    private void AddDetail(string title, string? value) // Shows a filled detail
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        AddHeading(title);
        Details.Add(new Label { Text = value, FontSize = 17, LineHeight = 1.2 });
    }

    private static string Terms(string title, IReadOnlyCollection<string> words) =>
        words.Count == 0 ? "" : $"{UiLanguage.Get(title)} · {string.Join(", ", words)}";

    private static string PartOfSpeech(CardDraft card) => UiLanguage.Get(card.PartOfSpeech switch
    {
        "noun" => "Noun",
        "verb" => "Verb",
        "adj" => "Adjective",
        "adv" => "Adverb",
        "pron" => "Pronoun",
        "prep" => "Preposition",
        "num" => "Numeral",
        "name" => "Proper noun",
        _ => card.PartOfSpeech ?? card.CardType.ToString()
    });

    private void AddRelatedGroup(VerticalStackLayout layout, string title, IReadOnlyCollection<string> words, CardDraft? card)
    {
        var filled = words.Where(word => !string.IsNullOrWhiteSpace(word)).Distinct().ToArray();
        if (filled.Length == 0) return;
        layout.Add(new Label { Text = UiLanguage.Get(title), FontAttributes = FontAttributes.Bold });
        var terms = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, FlowDirection = FlowDirection.LeftToRight };
        foreach (string word in filled)
        {
            var label = new Label { Text = word, Padding = new Thickness(9, 6), FontSize = 13 };
            label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#575561"), Color.FromArgb("#D2CDD9"));
            var chip = new Border
            {
                Content = label, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
                StrokeThickness = 1, Margin = new Thickness(0, 0, 6, 6)
            };
            SetChipStroke(chip, "#B9B5C2", "#726A80");
            chip.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F1EFF3"), Color.FromArgb("#3A3545"));
            terms.Children.Add(chip);
            if (card != null) _ = EnableRelatedCardAsync(chip, card, word);
        }
        layout.Add(terms);
    }

    private async Task EnableRelatedCardAsync(Border chip, CardDraft card, string word)
    {
        try
        {
            var matches = await SqliteDictionaryService.Default.LookupAsync(new(word, card.SourceLanguage, "und", 1));
            var entry = matches.FirstOrDefault();
            if (entry == null) return;
            var button = new Button
            {
                Text = word, FontSize = 13, MinimumHeightRequest = 32, Padding = new Thickness(9, 4),
                BorderWidth = 0, BackgroundColor = Colors.Transparent
            };
            SemanticProperties.SetDescription(button, $"{UiLanguage.Get("Add related card")} · {word}");
            button.Clicked += async (_, _) => await OpenRelatedCardAsync(button, card, word, entry);
            SetChipStroke(chip, "#BDA6E6", "#A48ACB");
            chip.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F1EBFF"), Color.FromArgb("#423454"));
            chip.Content = button;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

    private static void SetChipStroke(Border chip, string light, string dark) =>
        chip.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(Color.FromArgb(light)),
            new SolidColorBrush(Color.FromArgb(dark)));

    private async Task OpenRelatedCardAsync(Button button, CardDraft parent, string word, DictionaryEntry entry)
    {
        button.IsEnabled = false;
        try
        {
            string? destination = folder ?? parent.ScanFolders.FirstOrDefault() ?? parent.Categories.FirstOrDefault();
            var sense = entry.Senses.FirstOrDefault();
            string message = string.Join("\n", new[] { sense?.Definition, destination,
                UiLanguage.Get("Create or open this related card in the same folder?") }
                .Where(text => !string.IsNullOrWhiteSpace(text)));
            if (!await DisplayAlertAsync(entry.Headword, message, UiLanguage.Get("Add card"), UiLanguage.Get("Cancel")))
                return;
            var related = await model.CreateRelatedCardAsync(parent, word, destination);
            if (related != null) await Navigation.PushAsync(new CardsView(model, new[] { related }, folder: destination));
        }
        finally { button.IsEnabled = true; }
    }

    private static View? BuildInflectionView(CardDraft card)
    {
        var forms = card.DictionaryForms.Where(form => !string.IsNullOrWhiteSpace(form.Text) &&
            !form.Tags.Any(tag => tag is "table-tags" or "inflection-template" or "class")).ToArray();
        if (forms.Length == 0) return null;
        if (card.SourceLanguage != "de" || card.PartOfSpeech != "verb")
            return BuildTwoColumnTable(forms.Select(FormRow).Distinct());

        var pronouns = new[]
        {
            ("singular", "first-person", "ich"), ("singular", "second-person", "du"),
            ("singular", "third-person", "er/sie/es"), ("plural", "first-person", "wir"),
            ("plural", "second-person", "ihr"), ("plural", "third-person", "sie/Sie")
        };
        var table = new Grid { FlowDirection = FlowDirection.LeftToRight, ColumnSpacing = 4, RowSpacing = 1,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star) } };
        AddTableRow(table, 0, UiLanguage.Get("Person"), "Präsens", "Präteritum");
        foreach (var (number, person, pronoun) in pronouns)
        {
            string ForTense(string tense) => string.Join(" / ", forms.Where(form => form.Tags.Contains("indicative") &&
                form.Tags.Contains(tense) && form.Tags.Contains(number) && form.Tags.Contains(person))
                .Select(form => form.Text).Distinct());
            string present = ForTense("present");
            string past = ForTense("preterite");
            if (present.Length > 0 || past.Length > 0)
                AddTableRow(table, table.RowDefinitions.Count, pronoun, present, past);
        }
        var other = forms.Where(form => !form.Tags.Contains("indicative") ||
            !(form.Tags.Contains("present") || form.Tags.Contains("preterite")))
            .Select(FormRow).Distinct().ToArray();
        var content = new VerticalStackLayout { Spacing = 10 };
        if (table.RowDefinitions.Count > 1) content.Add(table);
        if (other.Length > 0)
            content.Add(CreateExpandable("Other verb forms", BuildTwoColumnTable(other)));
        return content.Count > 0 ? content : BuildTwoColumnTable(forms.Select(FormRow).Distinct());
    }

    private static bool IsGender(string tag) => tag is "masculine" or "feminine" or "neuter" or "common-gender";

    private static string FormatTags(IEnumerable<string> tags) =>
        string.Join(", ", tags.Where(tag => !string.IsNullOrWhiteSpace(tag)).Distinct().Select(UiLanguage.Get));

    private static (string Label, string Value) FormRow(DictionaryForm form) =>
        (FormatTags(form.Tags), form.Text);

    private static Grid BuildTwoColumnTable(IEnumerable<(string Label, string Value)> rows)
    {
        var table = new Grid { RowSpacing = 1, ColumnSpacing = 1,
            ColumnDefinitions = { new ColumnDefinition(new GridLength(2, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(3, GridUnitType.Star)) } };
        foreach (var (label, value) in rows)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var caption = new Label { Text = label, Padding = new Thickness(8, 6), FontSize = 13,
                FontAttributes = FontAttributes.Bold };
            caption.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#523987"), Color.FromArgb("#DFC9FF"));
            caption.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#EDE4FA"), Color.FromArgb("#423454"));
            var entry = new Label { Text = value, Padding = new Thickness(8, 6), FontSize = 15,
                FlowDirection = FlowDirection.LeftToRight };
            entry.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F8F5FC"), Color.FromArgb("#322A42"));
            table.Add(caption, 0, row);
            table.Add(entry, 1, row);
        }
        return table;
    }

    private static void AddTableRow(Grid table, int row, params string[] values)
    {
        table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int column = 0; column < values.Length; column++)
        {
            var cell = new Label { Text = values[column], Padding = new Thickness(6, 5), FontSize = 13,
                FontAttributes = row == 0 ? FontAttributes.Bold : FontAttributes.None };
            if (row % 2 == 0)
                cell.SetAppThemeColor(Label.BackgroundColorProperty, Color.FromArgb("#F1EBFF"), Color.FromArgb("#423454"));
            table.Add(cell, column, row);
        }
    }

    private void AddExpandable(string title, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        AddExpandable(title, new Label { Text = value, FontSize = 15, LineHeight = 1.2 });
    }

    private void AddExpandable(string title, View content) => Details.Add(CreateExpandable(title, content));

    private static View CreateExpandable(string title, View content)
    {
        content.IsVisible = false;
        var button = new Button { Text = $"▸ {UiLanguage.Get(title)}", HorizontalOptions = LayoutOptions.Start };
        button.Clicked += (_, _) =>
        {
            content.IsVisible = !content.IsVisible;
            button.Text = $"{(content.IsVisible ? "▾" : "▸")} {UiLanguage.Get(title)}";
        };
        return new VerticalStackLayout { Spacing = 8, Children = { button, content } };
    }

    private void AddHeading(string title) // Labels a card section
    {
        Details.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#D6CAEA") });
        var heading = new Label { Text = UiLanguage.Get(title), FontAttributes = FontAttributes.Bold, FontSize = 16 };
        heading.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#543B83"), Color.FromArgb("#DBC9FF"));
        Details.Add(heading);
    }

    private CancellationTokenSource? speech;

    protected override void OnDisappearing() // Stops pronunciation
    {
        speech?.Cancel();
        base.OnDisappearing();
    }

    private async void Speak(object? sender, EventArgs e) // Pronounces German text
    {
        var text = sender switch { ImageButton icon => icon.CommandParameter as string, Button chip => chip.CommandParameter as string, _ => null };
        if (string.IsNullOrWhiteSpace(text)) return;
        speech?.Cancel();
        using var request = new CancellationTokenSource();
        speech = request;
        try
        {
            var locales = await TextToSpeech.Default.GetLocalesAsync();
            request.Token.ThrowIfCancellationRequested();
            var german = locales.FirstOrDefault(locale => locale.Language.Split('-', '_')[0].Equals(cards[index].SourceLanguage, StringComparison.OrdinalIgnoreCase));
            if (german == null)
            {
                await DisplayAlertAsync("Pronunciation", "Install a speech voice for this card language in your device settings.", "OK");
                return;
            }
            await TextToSpeech.Default.SpeakAsync(text, new SpeechOptions { Locale = german }, request.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (!request.IsCancellationRequested)
        {
            await DisplayAlertAsync("Pronunciation", "Audio is unavailable. Check your device's speech voice for this card language.", "OK");
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            if (speech == request) speech = null;
        }
    }

    private void Previous(object? sender, EventArgs e) => Move(-1);
    private void Forward(object? sender, EventArgs e) => Move(1);

    private void Move(int offset)
    {
        int destination = index + offset;
        if (destination < 0 || destination >= cards.Count) return;
        index = destination;
        flipped = false;
        Render();
        _ = CompleteCurrentCardAsync();
    }

    private static string TranslationLanguageName(CardDraft card) =>
        LanguageRegistry.Default.Find(card.TranslationLanguage)?.Name ?? card.TranslationLanguage;

    private async void ChangeVariantLanguage(object? sender, EventArgs e)
    {
        int position = index;
        if (folderVariants?.ElementAtOrDefault(position) is not { Length: > 1 } alternatives) return;
        var languages = alternatives.Select(TranslationLanguageName).ToArray();
        string? selected = await DisplayActionSheetAsync(UiLanguage.Get("Target language"),
            UiLanguage.Get("Cancel"), null, languages);
        int choice = Array.IndexOf(languages, selected);
        if (choice < 0 || index != position || ReferenceEquals(cards[position], alternatives[choice])) return;
        cards[position] = alternatives[choice];
        Render();
        _ = CompleteCurrentCardAsync();
    }

    private void Turn(object? sender, EventArgs e) // Reveals the answer and records practice
    {
        flipped = !flipped;
        var card = cards[index];
        if (practice && flipped && reviewed.Add(card.Id))
        {
            card.ReviewCount++;
            card.LastReviewedAt = DateTimeOffset.Now;
            model.SaveLibrary();
        }
        Render();
    }

    private void Favorite(object? sender, EventArgs e) // Saves favorite status
    {
        cards[index].IsFavorite = !cards[index].IsFavorite;
        model.SaveLibrary();
        Render();
    }

    private void TogglePriority(object? sender, EventArgs e)
    {
        cards[index].IsUrgent = !cards[index].IsUrgent;
        model.SaveLibrary();
        Render();
    }
}
