using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>Dialog to type a word or phrase and create a card for it. State is in TextCardInputViewModel.</summary>
internal sealed class TextCardInputPage : ContentPage
{
    private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextCardInputViewModel model;

    /// <summary>Builds the dialog for text in <paramref name="sourceLanguage"/>.</summary>
    internal TextCardInputPage(string sourceLanguage)
    {
        model = new TextCardInputViewModel(sourceLanguage);
        BindingContext = model;
        Title = UiLanguage.Get("Enter text");
        var input = new Editor
        {
            Placeholder = UiLanguage.Get("Text to translate"),
            MaxLength = 2000, HeightRequest = 94, Keyboard = Keyboard.Text,
            FlowDirection = LanguageRegistry.Default.Find(sourceLanguage)?.RightToLeft == true
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
        input.SetBinding(Editor.TextProperty, nameof(TextCardInputViewModel.Text), BindingMode.TwoWay);
        var body = new VerticalStackLayout { Padding = 18, Spacing = 12, MaximumWidthRequest = 560,
            HorizontalOptions = LayoutOptions.Fill };
        body.Add(new Label { Text = Title, FontSize = 22, FontAttributes = FontAttributes.Bold });
        body.Add(input);
        var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        var cancel = new Button { Text = UiLanguage.Get("Cancel") };
        var create = new Button { Text = UiLanguage.Get("Create cards") };
        create.SetBinding(IsEnabledProperty, nameof(TextCardInputViewModel.CanCreate));
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        create.Clicked += async (_, _) =>
        {
            if (model.Accept()) await Navigation.PopModalAsync();
        };
        actions.Add(cancel);
        actions.Add(create, 1);
        body.Add(actions);
        Content = new ScrollView { Content = body };
    }

    /// <summary>The typed text after the dialog closes, or null when it was cancelled.</summary>
    internal Task<string?> Result => completion.Task;

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        completion.TrySetResult(model.Result);
    }
}
