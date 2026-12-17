using VocaLens.Services;
using VocaLens.ViewModels;
using VocaLens.Models;
using VocaLens.Services.Dictionaries;

namespace VocaLens.Views;

/// <summary>Card viewer page: shows one card at a time with front and back. State is in CardsViewModel.</summary>
public partial class CardsView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly CardsViewModel viewModel;
    private bool cardAnimating;
    private CardEditPage? editor;
    // The settings page that hosts a preview; dialogs are shown there.
    private ContentPage? previewOwner;

    internal CardsView(IPageFactory pages, CardsViewModel viewModel)
    {
        this.pages = pages;
        this.viewModel = viewModel;
        InitializeComponent();
        Surface.Gesture += AnimateCard;
        LexicalHeader.SpeechRequested += Speak;
        if (viewModel.IsPreview) CardActions.InputTransparent = true;
        else PageHeader.Attach(this, pages);
        ShowStatus();
        viewModel.Status.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(IAppStatus.Message)) MainThread.BeginInvokeOnMainThread(ShowStatus);
        };
        Render();
    }

    /// <summary>Builds the card surface only, for the appearance preview in settings.</summary>
    internal static View CreateAppearancePreview(IPageFactory pages, ContentPage owner, CardsViewModel preview)
    {
        var cardPage = new CardsView(pages, preview) { previewOwner = owner };
        View content = cardPage.Content;
        cardPage.Content = null;
        content.SetDynamicResource(FlowDirectionProperty, "UiFlow");
        return content;
    }

    private void ShowStatus()
    {
        OperationStatus.Text = viewModel.Status.Message;
        OperationStatus.IsVisible = !string.IsNullOrWhiteSpace(viewModel.Status.Message);
    }

    /// <summary>Displays the current face.</summary>
    private void Render()
    {
        speech?.Cancel();
        var card = viewModel.CurrentCard;
        if (!viewModel.IsPreview) BindingContext = card;
        Sound.Text = card?.Pronunciation;
        Empty.IsVisible = card == null;
        Front.IsVisible = card != null && !viewModel.IsFlipped;
        Back.IsVisible = card != null && viewModel.IsFlipped;
        Counter.Text = card == null ? "0 cards" : $"{viewModel.Index + 1} / {viewModel.Count}";
        VariantLanguage.IsVisible = viewModel.CurrentVariants.Length > 1;
        CardActions.IsVisible = card != null;
        RetryAI.IsVisible = card != null && viewModel.CanRetry(card);
        RetryAI.IsEnabled = !viewModel.Status.IsBusy;
        Heart.IsEnabled = Priority.IsEnabled = card != null;
        Edit.IsVisible = card != null && (viewModel.IsPreview || viewModel.IsSaved(card));
        if (card == null) return;
        if (card.NeedsAttention)
        {
            CardFrame.StrokeThickness = 2;
            CardFrame.Stroke = new SolidColorBrush(Color.FromArgb("#C62828"));
            CardFrame.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb("#FCE8E6"), Color.FromArgb("#3A2024"));
        }
        else
        {
            CardFrame.StrokeThickness = 1;
            CardFrame.SetDynamicResource(Border.StrokeProperty, "ThemeCardLine");
            CardFrame.SetDynamicResource(VisualElement.BackgroundColorProperty, "ThemeCard");
        }
        CardStatus.Text = card.GenerationStatus;
        CardStatus.IsVisible = !string.IsNullOrWhiteSpace(card.GenerationStatus);
        CardStatus.SetAppThemeColor(Label.TextColorProperty,
            card.NeedsAttention ? Color.FromArgb("#B42318") : Color.FromArgb("#64748B"),
            card.NeedsAttention ? Color.FromArgb("#FFB4AB") : Color.FromArgb("#B7C3D0"));
        Difficulty.IsVisible = viewModel.IsPreview || viewModel.IsSaved(card);
        Difficulty.Rating = card.ReviewDifficulty ?? 0;
        if (VariantLanguage.IsVisible)
            VariantLanguage.Text = TranslationLanguageName(card);
        FrontTitle.Text = card.CardTitle;
        SourceLanguageLabel.Text = (LanguageRegistry.Default.Find(card.SourceLanguage)?.Name ?? card.SourceLanguage).ToUpperInvariant();
        string? article = CardGrammar.Allows(card.PartOfSpeech, GrammarKind.Nominal) ? card.Article : null;
        if (article != null && card.CardTitle.StartsWith(article + " ", StringComparison.CurrentCultureIgnoreCase))
            article = null;
        FrontArticle.Text = article;
        FrontArticle.IsVisible = !string.IsNullOrWhiteSpace(article);
        Sound.IsVisible = !string.IsNullOrWhiteSpace(card.Pronunciation);
        bool hasMeaning = !string.IsNullOrWhiteSpace(card.Translation);
        Heart.SetDynamicResource(ImageButton.SourceProperty, card.IsFavorite ? "V9Icon_heart_active" : "V9Icon_heart");
        Priority.SetDynamicResource(ImageButton.SourceProperty, card.IsUrgent ? "V9Icon_star_active" : "V9Icon_star");
        Heart.BackgroundColor = Priority.BackgroundColor = Colors.Transparent;
        if (card.IsFavorite) Heart.SetDynamicResource(BackgroundColorProperty, "ThemeSoft");
        if (card.IsUrgent) Priority.SetDynamicResource(BackgroundColorProperty, "ThemeSoft");
        SemanticProperties.SetHint(Priority, UiLanguage.Get(card.IsUrgent ? "Remove priority" : "Mark for priority review"));
        Kind.Text = string.Join(" · ", new[] { PartOfSpeech(card), card.LanguageLevel }.Where(s => !string.IsNullOrWhiteSpace(s)));
        LexicalHeader.Show(card, PartOfSpeech(card));
        Details.Clear();
        if (!viewModel.IsFlipped) return;
        if (!string.Equals(card.Lemma, card.CardTitle, StringComparison.OrdinalIgnoreCase))
            AddDetail("Lemma", card.Lemma);

        var grammarRows = new[] { ("Gender", FormatTags(card.GrammarTags.Where(IsGender))) }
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
            AddExpandable(CardGrammar.Normalize(card.PartOfSpeech) == "verb" ? "Full conjugation" : "Inflected forms", inflected);
        string definitionTitle = string.IsNullOrWhiteSpace(card.DefinitionLanguage) ? UiLanguage.Get("Definition")
            : $"{UiLanguage.Get("Definition")} · {card.DefinitionLanguage.ToUpperInvariant()}";
        AddLexicalText(definitionTitle, card.Definition, card.DefinitionLanguage);
        if (!string.Equals(card.Definition, card.DefinitionTranslation, StringComparison.Ordinal))
            AddLexicalText("Definition translation", card.DefinitionTranslation, card.TranslationLanguage);
        if (card.DictionaryExamples.Count > 0)
        {
            AddHeading("Examples");
            foreach (var example in card.DictionaryExamples.Take(card.HasManualEdits ? card.DictionaryExamples.Count : 3))
            {
                Details.Add(new Label { Text = example.Text, FontSize = 17, LineHeight = 1.24 });
                if (!string.IsNullOrWhiteSpace(example.EnglishTranslation) &&
                    !string.Equals(example.Text, example.EnglishTranslation, StringComparison.Ordinal))
                    Details.Add(new Label { Text = $"EN · {example.EnglishTranslation}", FontSize = 16, LineHeight = 1.24 });
                if (!string.IsNullOrWhiteSpace(example.Translation) &&
                    (example.TranslationLanguage != "en" || (card.HasManualEdits &&
                        !string.Equals(example.EnglishTranslation, example.Translation, StringComparison.Ordinal))))
                    Details.Add(new Label { Text = $"{example.TranslationLanguage?.ToUpperInvariant()} · {example.Translation}", FontSize = 16, LineHeight = 1.28,
                        FlowDirection = example.TranslationLanguage is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight });
            }
        }
        if (card.DictionaryExamples.Count == 0 || card.HasManualEdits)
            AddDetail("Examples", string.Join("\n", card.Examples));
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
        AddDetail("Categories and tags", viewModel.FoldersAndTags(card));
    }

    private void AddLexicalText(string title, string? text, string? language)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        AddHeading(title);
        var value = new Label { Text = text, FontSize = 16, LineHeight = 1.24,
            FlowDirection = language is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        Details.Add(value);
    }

    /// <summary>Shows a filled detail.</summary>
    private void AddDetail(string title, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        AddHeading(title);
        Details.Add(new Label { Text = value, FontSize = 17, LineHeight = 1.2 });
    }

    private static string Terms(string title, IReadOnlyCollection<string> words) =>
        words.Count == 0 ? "" : $"{UiLanguage.Get(title)} · {string.Join(", ", words)}";

    private static string PartOfSpeech(Card card) =>
        UiLanguage.Get(CardGrammar.Label(card.PartOfSpeech) ?? card.CardType.ToString());

    private void AddRelatedGroup(VerticalStackLayout layout, string title, IReadOnlyCollection<string> words, Card? card)
    {
        var filled = words.Where(word => !string.IsNullOrWhiteSpace(word)).Distinct().ToArray();
        if (filled.Length == 0) return;
        layout.Add(new Label { Text = UiLanguage.Get(title), FontAttributes = FontAttributes.Bold });
        var terms = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, FlowDirection = FlowDirection.LeftToRight };
        foreach (string word in filled)
        {
            var label = new Label { Text = word, Padding = new Thickness(9, 6), FontSize = 13 };
            label.SetDynamicResource(Label.TextColorProperty, "ThemeCardMuted");
            var chip = new Border
            {
                Content = label, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
                StrokeThickness = 1, Margin = new Thickness(0, 0, 6, 6)
            };
            chip.SetDynamicResource(Border.StrokeProperty, "ThemeCardLine");
            chip.SetDynamicResource(BackgroundColorProperty, "ThemeCardRaised");
            terms.Children.Add(chip);
            if (!viewModel.IsPreview && card != null) _ = EnableRelatedCardAsync(chip, card, word);
        }
        layout.Add(terms);
    }

    private async Task EnableRelatedCardAsync(Border chip, Card card, string word)
    {
        try
        {
            var entry = await viewModel.FindRelatedEntryAsync(card, word);
            if (entry == null) return;
            var button = new Button
            {
                Text = word, FontSize = 13, MinimumHeightRequest = 32, Padding = new Thickness(9, 4),
                BorderWidth = 0, BackgroundColor = Colors.Transparent
            };
            SemanticProperties.SetDescription(button, $"{UiLanguage.Get("Add related card")} · {word}");
            button.Clicked += async (_, _) => await OpenRelatedCardAsync(button, card, word, entry);
            chip.SetDynamicResource(Border.StrokeProperty, "ThemeCardLine");
            chip.SetDynamicResource(BackgroundColorProperty, "ThemeCardRaised");
            button.SetDynamicResource(Button.TextColorProperty, "ThemeCardAccent");
            chip.Content = button;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

    private static void SetChipStroke(Border chip, string light, string dark) =>
        chip.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(Color.FromArgb(light)),
            new SolidColorBrush(Color.FromArgb(dark)));

    private async Task OpenRelatedCardAsync(Button button, Card parent, string word, DictionaryEntry entry)
    {
        button.IsEnabled = false;
        try
        {
            Guid destination = viewModel.RelatedCardFolder(parent);
            var sense = entry.Senses.FirstOrDefault();
            string message = string.Join("\n", new[] { sense?.Definition, viewModel.FolderPath(destination),
                UiLanguage.Get("Create or open this related card in the same folder?") }
                .Where(text => !string.IsNullOrWhiteSpace(text)));
            if (!await DisplayAlertAsync(entry.Headword, message, UiLanguage.Get("Add card"), UiLanguage.Get("Cancel")))
                return;
            var related = await viewModel.CreateRelatedCardAsync(parent, word, destination);
            if (related != null) await Navigation.PushAsync(pages.CreateCardPage([related], destination));
        }
        finally { button.IsEnabled = true; }
    }

    private static View? BuildInflectionView(Card card)
    {
        var forms = card.DictionaryForms.Where(form => !string.IsNullOrWhiteSpace(form.Text) &&
            CardGrammar.IsDisplayForm(form) && CardGrammar.Allows(card.PartOfSpeech, CardGrammar.FormKind(form))).ToArray();
        if (forms.Length == 0) return null;
        if (card.SourceLanguage != "de" || CardGrammar.Normalize(card.PartOfSpeech) != "verb")
            return BuildFormPager(forms);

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
        if (rows.Length == 0) return BuildFormPager(forms);

        var content = new VerticalStackLayout { Spacing = 10 };
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacCatalyst())
        {
            var table = ConjugationTable(3);
            AddTableRow(table, 0, UiLanguage.Get("Person"), "Präsens", "Präteritum");
            foreach (var row in rows)
                AddTableRow(table, table.RowDefinitions.Count, row.Person, ShowForm(row.Present), ShowForm(row.Past));
            content.Add(table);
        }
        else
        {
            AddMobileTense("Präsens", rows.Select(row => (row.Person, row.Present)));
            AddMobileTense("Präteritum", rows.Select(row => (row.Person, row.Past)));
        }

        var other = forms.Where(form => !summarized.Contains(form)).ToArray();
        if (other.Length > 0)
            content.Add(CreateExpandable("Other verb forms", BuildFormPager(other)));
        return content;

        void AddMobileTense(string title, IEnumerable<(string Person, string Value)> cells)
        {
            var entries = cells.ToArray();
            if (!entries.Any(entry => entry.Value.Length > 0)) return;
            var table = ConjugationTable(2);
            AddTableRow(table, 0, UiLanguage.Get("Person"), title);
            foreach (var (person, value) in entries)
                AddTableRow(table, table.RowDefinitions.Count, person, ShowForm(value));
            content.Add(table);
        }
    }

    private static string ShowForm(string text) => text.Length == 0 ? "—" : text;

    private static Grid ConjugationTable(int columns)
    {
        var table = new Grid { FlowDirection = FlowDirection.LeftToRight, ColumnSpacing = 4, RowSpacing = 1 };
        table.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(2, GridUnitType.Star)));
        for (int i = 1; i < columns; i++)
            table.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(3, GridUnitType.Star)));
        return table;
    }

    private static CardFormPager BuildFormPager(IEnumerable<DictionaryForm> source)
    {
        var forms = source.DistinctBy(form => (FormRow(form), CardGrammar.Section(form))).ToArray();
        var pager = new CardFormPager(i => BuildTwoColumnTable(new[] { FormRow(forms[i]) }));
        pager.SetForms(forms.Select((form, i) => (i, CardGrammar.Section(form))));
        return pager;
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
            caption.SetDynamicResource(Label.TextColorProperty, "ThemeAccent");
            caption.SetDynamicResource(BackgroundColorProperty, "ThemeCardRaised");
            var entry = new Label { Text = value, Padding = new Thickness(8, 6), FontSize = 15,
                FlowDirection = FlowDirection.LeftToRight };
            entry.SetDynamicResource(BackgroundColorProperty, "ThemeCard");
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
                FontAttributes = row == 0 ? FontAttributes.Bold : FontAttributes.None,
                LineBreakMode = LineBreakMode.WordWrap, VerticalTextAlignment = TextAlignment.Center };
            if (row % 2 == 0)
                cell.SetDynamicResource(Label.BackgroundColorProperty, "ThemeCardRaised");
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

    /// <summary>Labels a card section.</summary>
    private void AddHeading(string title)
    {
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BoxView.ColorProperty, "ThemeBorder");
        Details.Add(divider);
        var heading = new Label { Text = UiLanguage.Get(title), FontAttributes = FontAttributes.Bold, FontSize = 16 };
        heading.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
        Details.Add(heading);
    }

    private CancellationTokenSource? speech;

    /// <summary>Stops pronunciation.</summary>
    protected override void OnDisappearing()
    {
        Surface.CancelAnimations();
        speech?.Cancel();
        base.OnDisappearing();
    }

    /// <summary>Pronounces German text.</summary>
    private async void Speak(object? sender, EventArgs e)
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
            var german = locales.FirstOrDefault(locale => locale.Language.Split('-', '_')[0].Equals(viewModel.CurrentCard?.SourceLanguage, StringComparison.OrdinalIgnoreCase));
            if (german == null)
            {
                await (previewOwner ?? this).DisplayAlertAsync("Pronunciation", "Install a speech voice for this card language in your device settings.", "OK");
                return;
            }
            await TextToSpeech.Default.SpeakAsync(text, new SpeechOptions { Locale = german }, request.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (!request.IsCancellationRequested)
        {
            await (previewOwner ?? this).DisplayAlertAsync("Pronunciation", "Audio is unavailable. Check your device's speech voice for this card language.", "OK");
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            if (speech == request) speech = null;
        }
    }

    private async void AnimateCard(int offset)
    {
        if (cardAnimating || editor != null || !viewModel.CanMove(offset)) return;
        cardAnimating = true;
        try
        {
            if (offset == 0)
            {
                if (await Surface.RotateYToAsync(75, 85, Easing.CubicIn)) return;
                Turn();
                Surface.RotationY = -75;
                await Surface.RotateYToAsync(0, 105, Easing.CubicOut);
            }
            else
            {
                double distance = Math.Min(44, Surface.Width / 6);
                if (await Surface.TranslateToAsync(-distance * offset, 0, 85, Easing.CubicIn)) return;
                Move(offset);
                Surface.TranslationX = distance * offset;
                await Surface.TranslateToAsync(0, 0, 115, Easing.CubicOut);
            }
        }
        finally
        {
            Surface.TranslationX = Surface.RotationY = 0;
            cardAnimating = false;
        }
    }

    private void Move(int offset)
    {
        if (viewModel.Move(offset)) Render();
    }

    private static string TranslationLanguageName(Card card) =>
        LanguageRegistry.Default.Find(card.TranslationLanguage)?.Name ?? card.TranslationLanguage;

    private async void ChangeVariantLanguage(object? sender, EventArgs e)
    {
        int position = viewModel.Index;
        var alternatives = viewModel.CurrentVariants;
        if (alternatives.Length < 2) return;
        var languages = alternatives.Select(TranslationLanguageName).ToArray();
        string? selected = await DisplayActionSheetAsync(UiLanguage.Get("Target language"),
            UiLanguage.Get("Cancel"), null, languages);
        int choice = Array.IndexOf(languages, selected);
        if (choice >= 0 && viewModel.Index == position && viewModel.ShowVariant(alternatives[choice])) Render();
    }

    /// <summary>Turns the card; in practice mode this records a review.</summary>
    private void Turn()
    {
        viewModel.Flip();
        Render();
    }

    private async void EditCard(object? sender, EventArgs e)
    {
        if (editor != null || viewModel.CurrentCard is not { } card || !viewModel.IsSaved(card)) return;
        if (viewModel.Status.IsBusy)
        {
            await DisplayAlertAsync(UiLanguage.Get("Edit card"), UiLanguage.Get("Another card request is running"), "OK");
            return;
        }

        var editPage = new CardEditPage(card, () => viewModel.SaveEditedCard(card));
        editor = editPage;
        try
        {
            await Navigation.PushModalAsync(editPage);
            bool saved = await editPage.Completion;
            editor = null;
            if (!saved) return;
            Render();
            if (card.NeedsEnrichment) await RetryAsync(card);
        }
        finally { editor = null; }
    }

    private async void RetryWithAI(object? sender, EventArgs e)
    {
        if (viewModel.CurrentCard is { } card && viewModel.CanRetry(card)) await RetryAsync(card);
    }

    private async Task RetryAsync(Card card)
    {
        RetryAI.IsEnabled = false;
        try
        {
            await viewModel.RetryAsync(card);
        }
        finally
        {
            RetryAI.IsEnabled = true;
            Render();
        }
    }

    private async void ChangeDifficulty(object? sender, int rating)
    {
        if (viewModel.CurrentCard is not { } card || !viewModel.IsSaved(card)) return;
        if (viewModel.SetDifficulty(rating))
            Render();
        else
            await DisplayAlertAsync(UiLanguage.Get("Difficulty"), UiLanguage.Get("Could not save cards on this device."), "OK");
    }

    private void Favorite(object? sender, EventArgs e)
    {
        viewModel.ToggleFavorite();
        Render();
    }

    private void TogglePriority(object? sender, EventArgs e)
    {
        viewModel.ToggleUrgent();
        Render();
    }
}
