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
        Counter.Text = viewModel.CounterText;
        VariantLanguage.IsVisible = viewModel.CurrentVariants.Length > 1;
        CardActions.IsVisible = card != null;
        RetryAI.IsVisible = card != null && viewModel.CanRetry(card);
        RetryAI.IsEnabled = !viewModel.Status.IsBusy;
        Heart.IsEnabled = Priority.IsEnabled = card != null;
        Edit.IsVisible = card != null && viewModel.CanRateAndEdit(card);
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
        Difficulty.IsVisible = viewModel.CanRateAndEdit(card);
        Difficulty.Rating = card.ReviewDifficulty ?? 0;
        if (VariantLanguage.IsVisible)
            VariantLanguage.Text = CardDetails.LanguageName(card.TranslationLanguage);
        FrontTitle.Text = card.CardTitle;
        SourceLanguageLabel.Text = CardDetails.LanguageName(card.SourceLanguage).ToUpperInvariant();
        string? article = CardDetails.FrontArticle(card);
        FrontArticle.Text = article;
        FrontArticle.IsVisible = article != null;
        Sound.IsVisible = !string.IsNullOrWhiteSpace(card.Pronunciation);
        Heart.SetDynamicResource(ImageButton.SourceProperty, card.IsFavorite ? "V9Icon_heart_active" : "V9Icon_heart");
        Priority.SetDynamicResource(ImageButton.SourceProperty, card.IsUrgent ? "V9Icon_star_active" : "V9Icon_star");
        Heart.BackgroundColor = Priority.BackgroundColor = Colors.Transparent;
        if (card.IsFavorite) Heart.SetDynamicResource(BackgroundColorProperty, "ThemeSoft");
        if (card.IsUrgent) Priority.SetDynamicResource(BackgroundColorProperty, "ThemeSoft");
        SemanticProperties.SetHint(Priority, UiLanguage.Get(card.IsUrgent ? "Remove priority" : "Mark for priority review"));
        Kind.Text = CardDetails.KindLine(card);
        LexicalHeader.Show(card, CardDetails.PartOfSpeech(card));
        Details.Clear();
        if (!viewModel.IsFlipped) return;
        foreach (var detail in viewModel.BackDetails(card)) Details.Add(CreateDetailView(detail));
    }

    // Turns one block from CardDetails into controls.
    private View CreateDetailView(CardDetail detail) => detail switch
    {
        DetailHeading heading => CreateHeading(heading.Title),
        DetailText text => CreateText(text),
        DetailTable table => BuildTwoColumnTable(table.Rows),
        DetailWords words => CreateWordGroup(words),
        DetailFolded folded => CreateFolded(folded),
        DetailForms forms => BuildFormPager(forms.Forms),
        DetailConjugation conjugation => CreateConjugation(conjugation),
        _ => new ContentView()
    };

    private static View CreateText(DetailText detail)
    {
        var (size, lineHeight) = detail.Kind switch
        {
            DetailTextKind.Lexical => (16d, 1.24),
            DetailTextKind.Example => (17d, 1.24),
            DetailTextKind.EnglishExample => (16d, 1.24),
            DetailTextKind.ExampleTranslation => (16d, 1.28),
            DetailTextKind.Note => (15d, 1d),
            DetailTextKind.Folded => (15d, 1.2),
            _ => (17d, 1.2)
        };
        var label = new Label { Text = detail.Text, FontSize = size };
        if (lineHeight != 1d) label.LineHeight = lineHeight;
        if (detail.Kind is DetailTextKind.Lexical or DetailTextKind.ExampleTranslation)
            label.FlowDirection = detail.Language is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        return label;
    }

    // A section heading with a divider line above it.
    private static View CreateHeading(string title)
    {
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BoxView.ColorProperty, "ThemeBorder");
        var heading = new Label { Text = UiLanguage.Get(title), FontAttributes = FontAttributes.Bold, FontSize = 16 };
        heading.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
        return new VerticalStackLayout { Spacing = 10, Children = { divider, heading } };
    }

    // A folded section. One block is shown as it is; several blocks are stacked.
    private View CreateFolded(DetailFolded folded)
    {
        View content;
        if (folded.Content.Count == 1 && folded.Content[0] is not DetailWords)
            content = CreateDetailView(folded.Content[0]);
        else
        {
            var group = new VerticalStackLayout { Spacing = 10 };
            foreach (var item in folded.Content) group.Add(CreateDetailView(item));
            content = group;
        }
        return CreateExpandable(folded.Title, content);
    }

    // A title and a row of word chips. Chips of related words can open a new card.
    private View CreateWordGroup(DetailWords words)
    {
        var layout = new VerticalStackLayout { Spacing = 10 };
        layout.Add(new Label { Text = UiLanguage.Get(words.Title), FontAttributes = FontAttributes.Bold });
        var terms = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, FlowDirection = FlowDirection.LeftToRight };
        foreach (string word in words.Words)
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
            if (words.RelatedTo is { } card) _ = EnableRelatedCardAsync(chip, card, word);
        }
        layout.Add(terms);
        return layout;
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

    // German verb table: a three-column table on desktop, one table per tense on phones.
    private static View CreateConjugation(DetailConjugation conjugation)
    {
        var rows = conjugation.Rows;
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
        if (conjugation.OtherForms.Count > 0)
            content.Add(CreateExpandable("Other verb forms", BuildFormPager(conjugation.OtherForms)));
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
        var forms = source.DistinctBy(form => (CardDetails.FormRow(form), CardGrammar.Section(form))).ToArray();
        var pager = new CardFormPager(i => BuildTwoColumnTable(new[] { CardDetails.FormRow(forms[i]) }));
        pager.SetForms(forms.Select((form, i) => (i, CardGrammar.Section(form))));
        return pager;
    }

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

    private CancellationTokenSource? speech;

    /// <summary>Redraws the card, which may have been completed in the background, and listens for more changes.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (viewModel.IsPreview) return;
        viewModel.CardUpdatedInBackground -= RedrawUpdatedCard;
        viewModel.CardUpdatedInBackground += RedrawUpdatedCard;
        Render();
    }

    /// <summary>Redraws the shown card when the background AI queue changed it.</summary>
    private void RedrawUpdatedCard(Card card)
    {
        if (editor == null && viewModel.CurrentCard == card) Render();
    }

    /// <summary>Stops pronunciation and stops listening for background changes.</summary>
    protected override void OnDisappearing()
    {
        viewModel.CardUpdatedInBackground -= RedrawUpdatedCard;
        Surface.CancelAnimations();
        speech?.Cancel();
        base.OnDisappearing();
    }

    /// <summary>Reads the word aloud; shows a message when no voice is installed.</summary>
    private async void Speak(object? sender, EventArgs e)
    {
        var text = sender switch { ImageButton icon => icon.CommandParameter as string, Button chip => chip.CommandParameter as string, _ => null };
        if (string.IsNullOrWhiteSpace(text)) return;
        speech?.Cancel();
        using var request = new CancellationTokenSource();
        speech = request;
        try
        {
            var result = await viewModel.SpeakAsync(text, request.Token);
            string? problem = result switch
            {
                SpeechResult.NoVoice => "Install a speech voice for this card language in your device settings.",
                SpeechResult.Failed => "Audio is unavailable. Check your device's speech voice for this card language.",
                _ => null
            };
            if (problem != null) await (previewOwner ?? this).DisplayAlertAsync("Pronunciation", problem, "OK");
        }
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

    private async void ChangeVariantLanguage(object? sender, EventArgs e)
    {
        int position = viewModel.Index;
        var alternatives = viewModel.CurrentVariants;
        if (alternatives.Length < 2) return;
        var languages = alternatives.Select(variant => CardDetails.LanguageName(variant.TranslationLanguage)).ToArray();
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

        var editPage = new CardEditPage(viewModel.CreateEditor(card));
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
