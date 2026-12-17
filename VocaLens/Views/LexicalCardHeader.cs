using VocaLens.Models;
using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>Top of a card: word, article, part of speech and pronunciation button.</summary>
public sealed class LexicalCardHeader : ContentView
{
    private readonly Label kind = new() { FontSize = 12, FontAttributes = FontAttributes.Bold };
    private readonly Label article = new() { FontSize = 22, VerticalOptions = LayoutOptions.Center };
    private readonly Label title = new() { FontSize = 29, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly Label meaning = new() { FontSize = 23, LineHeight = 1.25 };
    private readonly FlexLayout forms = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, FlowDirection = FlowDirection.LeftToRight };
    private readonly ImageButton sound = new();
    private readonly Border badge;

    public LexicalCardHeader()
    {
        kind.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
        article.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
        title.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
        badge = new Border { Content = kind, HorizontalOptions = LayoutOptions.Start,
            Padding = new Thickness(7, 3), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 4 } };
        badge.SetDynamicResource(BackgroundColorProperty, "ThemeCardRaised");
        sound.SetDynamicResource(StyleProperty, "ToolbarIconButton");
        sound.SetDynamicResource(ImageButton.SourceProperty, "V9Icon_volume");
        SemanticProperties.SetDescription(sound, UiLanguage.Get("Listen to pronunciation"));
        sound.Clicked += (sender, args) => SpeechRequested?.Invoke(sender, args);

        var heading = new Grid { ColumnSpacing = 6,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        heading.Add(article);
        heading.Add(title, 1);
        heading.Add(sound, 2);
        Content = new VerticalStackLayout { Spacing = 5, Children = { badge, heading, forms, meaning } };
    }

    internal event EventHandler? SpeechRequested;

    /// <summary>Shows the word, article and part of speech of a card.</summary>
    internal void Show(Card card, string partOfSpeech)
    {
        title.Text = card.CardTitle;
        sound.CommandParameter = card.CardTitle;
        kind.Text = string.Join(" · ", new[] { partOfSpeech, card.LanguageLevel }.Where(x => !string.IsNullOrWhiteSpace(x)));
        badge.IsVisible = !string.IsNullOrWhiteSpace(kind.Text);
        string? prefix = CardGrammar.Allows(card.PartOfSpeech, GrammarKind.Nominal) ? card.Article : null;
        article.IsVisible = !string.IsNullOrWhiteSpace(prefix) &&
            !card.CardTitle.StartsWith(prefix + " ", StringComparison.CurrentCultureIgnoreCase);
        article.Text = prefix;

        forms.Children.Clear();
        var rows = new (string Label, string? Value, GrammarKind Kind)[]
        {
            ("Plural", card.Plural, GrammarKind.Nominal),
            ("Genitive", card.Genitive, GrammarKind.Nominal),
            ("Präteritum", card.Praeteritum, GrammarKind.Verbal),
            ("Partizip II", card.PartizipII, GrammarKind.Verbal),
            ("Auxiliary", card.AuxiliaryVerb, GrammarKind.Verbal),
            ("Comparative", card.DictionaryForms.FirstOrDefault(form => form.Tags is ["comparative"])?.Text, GrammarKind.Degree),
            ("Superlative", card.DictionaryForms.FirstOrDefault(form => form.Tags is ["superlative"])?.Text, GrammarKind.Degree)
        };
        foreach (var (label, value, grammar) in rows)
        {
            if (string.IsNullOrWhiteSpace(value) || !CardGrammar.Allows(card.PartOfSpeech, grammar)) continue;
            var pair = new HorizontalStackLayout { Spacing = 5, Margin = new Thickness(0, 0, 13, 5) };
            var caption = new Label { Text = UiLanguage.Get(label), FontSize = 11, VerticalOptions = LayoutOptions.Center };
            caption.SetDynamicResource(Label.TextColorProperty, "ThemeCardMuted");
            var form = new Label { Text = value, FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
            form.SetDynamicResource(Label.TextColorProperty, "ThemeCardAccent");
            pair.Add(caption);
            pair.Add(form);
            forms.Children.Add(pair);
        }
        forms.IsVisible = forms.Children.Count > 0;
        bool translated = !string.IsNullOrWhiteSpace(card.Translation);
        meaning.Text = translated ? card.Translation : UiLanguage.Get("Translation pending");
        meaning.FontSize = translated ? 23 : 15;
        meaning.FlowDirection = translated && card.TranslationLanguage is "fa" or "ar"
            ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
