using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>
/// Form to edit all fields of a card. The fields, the grammar rules and saving are in CardEditViewModel;
/// this page only builds the inputs and shows messages.
/// </summary>
internal sealed class CardEditPage : ContentPage
{
    private readonly CardEditViewModel model;
    private readonly VerticalStackLayout fields = new() { Spacing = 12 };
    private readonly Button save;
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<(Border Frame, GrammarField Field)> grammarFrames = [];
    private Label warning = null!;
    private Border conflicts = null!;
    private Label conflictTitle = null!;
    private CardFormPager conflictingForms = null!;
    private CardFormPager fittingForms = null!;
    private VerticalStackLayout formsSection = null!;
    private bool closing;

    /// <summary>True after the card was saved with changes.</summary>
    internal bool Saved => model.IsSaved;

    /// <summary>Finishes when the page closes; the result is <see cref="Saved"/>.</summary>
    internal Task<bool> Completion => completion.Task;

    /// <summary>Builds the form for the card in <paramref name="model"/>.</summary>
    internal CardEditPage(CardEditViewModel model)
    {
        this.model = model;
        save = new Button { Text = UiLanguage.Get("Save") };
        save.SetDynamicResource(BackgroundColorProperty, "ThemePrimary");
        save.SetDynamicResource(Button.TextColorProperty, "ThemeOnPrimary");
        var cancel = SecondaryButton(UiLanguage.Get("Cancel"));
        Title = UiLanguage.Get("Edit card");
        SetDynamicResource(FlowDirectionProperty, "UiFlow");
        SetDynamicResource(BackgroundColorProperty, "ThemeCanvas");

        AddInput(fields, model.Title);
        AddInput(fields, model.Translation);
        AddInput(fields, model.Definition);

        var examples = new VerticalStackLayout { Spacing = 12 };
        fields.Add(examples);
        foreach (var example in model.Examples) AddExampleInputs(examples, example);
        var addExample = SecondaryButton(UiLanguage.Get("Add example"));
        addExample.HorizontalOptions = LayoutOptions.Start;
        addExample.Clicked += (_, _) => AddExampleInputs(examples, model.AddExample()).Focus();
        fields.Add(addExample);

        AddGrammarInputs();
        AddInput(fields, model.DefinitionTranslation);
        AddSection(fields, "Grammar and spelling", section => { foreach (var field in model.GrammarSection) AddInput(section, field); });
        AddSection(fields, "Related words and usage", section => { foreach (var field in model.RelatedSection) AddInput(section, field); });

        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(CardEditViewModel.CanSave)) ShowValidation();
        };
        ShowValidation();

        cancel.Clicked += async (_, _) => await CloseAsync();
        save.Clicked += async (_, _) => await SaveAsync();

        var header = new VerticalStackLayout { Spacing = 4 };
        header.Add(new Label { Text = Title, FontSize = 26, FontAttributes = FontAttributes.Bold });
        header.Add(new Label { Text = model.Subtitle, FlowDirection = Direction(model.Card.SourceLanguage) });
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

    private async Task SaveAsync()
    {
        if (closing || !model.CanSave) return;
        if (model.HasTranslationWithoutExample)
        {
            await DisplayAlertAsync(Title, UiLanguage.Get("Enter the example text before adding its translation."), "OK");
            return;
        }
        if (model.Save() == CardEditResult.SaveFailed)
        {
            await DisplayAlertAsync(Title, UiLanguage.Get("Could not save cards on this device."), "OK");
            return;
        }
        await CloseAsync();
    }

    // Part of speech picker, the grammar fields and the inflected forms.
    private void AddGrammarInputs()
    {
        var type = new Picker { ItemsSource = model.PartOfSpeechNames.Select(UiLanguage.Get).ToArray(), SelectedIndex = model.SelectedTypeIndex };
        fields.Add(new Label { Text = UiLanguage.Get("Part of speech"), FontAttributes = FontAttributes.Bold, FontSize = 14 });
        SemanticProperties.SetDescription(type, UiLanguage.Get("Part of speech"));
        type.SelectedIndexChanged += (_, _) =>
        {
            model.SelectedTypeIndex = type.SelectedIndex;
            ShowForms();
        };
        fields.Add(type);

        warning = new Label { Text = UiLanguage.Get("Clear the highlighted fields before saving."), IsVisible = false };
        warning.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#A2263C"), Color.FromArgb("#FF9BAA"));
        fields.Add(warning);
        foreach (var field in model.GrammarFields)
        {
            var row = new VerticalStackLayout { Spacing = 4 };
            AddInput(row, field.Field);
            var frame = new Border { Content = row, Padding = 5, StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 } };
            grammarFrames.Add((frame, field));
            fields.Add(frame);
        }

        conflictTitle = new Label { FontAttributes = FontAttributes.Bold };
        var clearConflicts = SecondaryButton(UiLanguage.Get("Clear incompatible forms"));
        clearConflicts.Clicked += (_, _) =>
        {
            model.ClearConflictingForms();
            ShowForms();
        };
        conflictingForms = CreateFormPager(markConflicts: true);
        conflicts = new Border { Padding = 8, Stroke = new SolidColorBrush(Color.FromArgb("#C7435B")),
            StrokeThickness = 2, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 },
            Content = new VerticalStackLayout { Spacing = 6, Children = { conflictTitle, conflictingForms, clearConflicts } }, IsVisible = false };
        fields.Add(conflicts);
        fittingForms = CreateFormPager(markConflicts: false);
        formsSection = AddSection(fields, "Inflected forms", group => group.Add(fittingForms));
        ShowForms();
    }

    private CardFormPager CreateFormPager(bool markConflicts) => new(i =>
    {
        var input = new Entry { Text = model.FormValue(i), FlowDirection = Direction(model.Card.SourceLanguage) };
        var row = new VerticalStackLayout();
        AddLabeledInput(row, model.FormLabel(i), input);
        var frame = new Border { Padding = 4, Content = row, StrokeThickness = markConflicts ? 1 : 0,
            Stroke = new SolidColorBrush(Color.FromArgb("#C7435B")) };
        input.TextChanged += (_, _) =>
        {
            model.SetFormValue(i, input.Text);
            if (markConflicts) frame.StrokeThickness = model.IsConflictingForm(i) ? 1 : 0;
        };
        return frame;
    });

    private void ShowForms()
    {
        conflictingForms.SetForms(model.ConflictingForms());
        var fitting = model.FittingForms().ToArray();
        fittingForms.SetForms(fitting);
        formsSection.IsVisible = fitting.Length > 0;
        ShowValidation();
    }

    private void ShowValidation()
    {
        if (warning == null) return;
        foreach (var (frame, field) in grammarFrames)
        {
            frame.IsVisible = field.IsShown;
            frame.StrokeThickness = field.IsIncompatible ? 2 : 0;
            frame.Stroke = new SolidColorBrush(field.IsIncompatible ? Color.FromArgb("#C7435B") : Colors.Transparent);
        }
        conflictTitle.Text = $"{UiLanguage.Get("Incompatible forms")} ({model.ConflictCount})";
        conflicts.IsVisible = model.ConflictCount > 0;
        warning.IsVisible = model.ShowWarning;
        save.IsEnabled = model.CanSave;
    }

    private async Task CloseAsync()
    {
        if (closing) return;
        closing = true;
        await Navigation.PopModalAsync();
    }

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        completion.TrySetResult(Saved);
    }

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

    // Creates an entry or editor bound to the field's text.
    private static InputView AddInput(VerticalStackLayout group, EditField field)
    {
        InputView input = field.IsMultiline
            ? new Editor { AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 64 }
            : new Entry { MinimumHeightRequest = 38 };
        input.FlowDirection = Direction(field.Language);
        input.BindingContext = field;
        input.SetBinding(InputView.TextProperty, nameof(EditField.Text), BindingMode.TwoWay);
        AddLabeledInput(group, field.Label, input);
        return input;
    }

    private InputView AddExampleInputs(VerticalStackLayout group, ExampleFields example)
    {
        var text = AddInput(group, example.Text);
        text.MinimumHeightRequest = 58;
        AddInput(group, example.Translation).MinimumHeightRequest = 46;
        return text;
    }

    private static void AddLabeledInput(VerticalStackLayout group, string label, InputView input)
    {
        var row = new VerticalStackLayout { Spacing = 4 };
        string caption = UiLanguage.Get(label);
        row.Add(new Label { Text = caption, FontAttributes = FontAttributes.Bold, FontSize = 14 });
        SemanticProperties.SetDescription(input, caption);
        input.SetDynamicResource(BackgroundColorProperty, "ThemeSurface");
        row.Add(input);
        group.Add(row);
    }

    // A folded section; its inputs are created the first time it is opened.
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
}
