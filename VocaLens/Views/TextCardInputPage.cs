using VocaLens.Services;

namespace VocaLens.Views;

/// <summary>Dialog to type a word or phrase and create a card for it.</summary>
internal sealed class TextCardInputPage : ContentPage
{
    private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Editor input;
    private string? result;

    internal TextCardInputPage(string sourceLanguage)
    {
        Title = UiLanguage.Get("Enter text");
        input = new Editor
        {
            Placeholder = UiLanguage.Get("Text to translate"),
            MaxLength = 2000, HeightRequest = 94, Keyboard = Keyboard.Text,
            FlowDirection = LanguageRegistry.Default.Find(sourceLanguage)?.RightToLeft == true
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
        var body = new VerticalStackLayout { Padding = 18, Spacing = 12, MaximumWidthRequest = 560,
            HorizontalOptions = LayoutOptions.Fill };
        body.Add(new Label { Text = Title, FontSize = 22, FontAttributes = FontAttributes.Bold });
        body.Add(input);
        var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        var cancel = new Button { Text = UiLanguage.Get("Cancel") };
        var create = new Button { Text = UiLanguage.Get("Create cards"), IsEnabled = false };
        input.TextChanged += (_, _) => create.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        create.Clicked += async (_, _) =>
        {
            result = input.Text.Trim();
            await Navigation.PopModalAsync();
        };
        actions.Add(cancel);
        actions.Add(create, 1);
        body.Add(actions);
        Content = new ScrollView { Content = body };
    }

    internal Task<string?> Result => completion.Task;

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        completion.TrySetResult(result);
    }

}
