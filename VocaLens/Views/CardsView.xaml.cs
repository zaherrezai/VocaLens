using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class CardsView : ContentPage
{
    private readonly ScannerViewModel model;
    private List<CardDraft> cards = [];
    private int index;
    private bool flipped;

    internal CardsView(ScannerViewModel model) // Opens the saved library
    {
        this.model = model;
        InitializeComponent();
        Period.ItemsSource = new[] { "All dates", "Today", "Past 7 days", "Past month" };
        Weekday.ItemsSource = new[] { "Every weekday" }.Concat(Enum.GetNames<DayOfWeek>()).ToArray();
        Period.SelectedIndex = Weekday.SelectedIndex = 0;
        Refresh();
    }

    private static string Normalize(string term) // Matches common grammar labels
    {
        return term.Trim().ToLowerInvariant() switch
        {
            "v" or "verben" or "verbs" => "verb",
            "adjektiv" or "adj" or "adjectives" => "adjective",
            "nomen" or "substantiv" or "nouns" => "noun",
            "phrases" => "phrase",
            "words" => "word",
            var value => value
        };
    }

    private static string[] Terms(string? text) // Reads comma-separated terms
    {
        return (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Normalize).ToArray();
    }

    private void Refresh() // Applies all practice filters
    {
        var include = Terms(Include.Text);
        var exclude = Terms(Exclude.Text);
        var today = DateTime.Today;
        var start = Period.SelectedIndex switch { 1 => today, 2 => today.AddDays(-6), 3 => today.AddMonths(-1), _ => DateTime.MinValue };
        cards = model.Library.Reverse().Where(card =>
        {
            var date = card.CreatedAt.Date;
            var labels = card.Categories.Concat(card.Tags).Append(card.CardType.ToString()).Append(card.PartOfSpeech ?? "").Select(Normalize).ToHashSet();
            return date >= start && (Weekday.SelectedIndex <= 0 || (int)date.DayOfWeek == Weekday.SelectedIndex - 1)
                && (!Favorites.IsChecked || card.IsFavorite) && (include.Length == 0 || include.Any(labels.Contains)) && !exclude.Any(labels.Contains);
        }).ToList();
        index = 0;
        flipped = false;
        Render();
    }

    private void Render() // Displays the current face
    {
        var card = cards.ElementAtOrDefault(index);
        BindingContext = card;
        Empty.IsVisible = card == null;
        Front.IsVisible = card != null && !flipped;
        Back.IsVisible = card != null && flipped;
        Counter.Text = card == null ? "0 cards" : $"{index + 1} / {cards.Count}";
        Prev.IsEnabled = index > 0;
        Next.IsEnabled = index + 1 < cards.Count;
        Flip.IsEnabled = Heart.IsEnabled = card != null;
        if (card == null) return;
        Heart.Text = card.IsFavorite ? "♥" : "♡";
        Kind.Text = string.Join(" · ", new[] { card.CardType.ToString(), card.PartOfSpeech, card.LanguageLevel }.Where(s => !string.IsNullOrWhiteSpace(s)));
        Details.Clear();
        if (!flipped) return;
        AddDetail("Definition (DE)", card.Definition);
        AddDetail("Examples", string.Join("\n", card.Examples));
        AddDetail("Synonyms", string.Join(", ", card.Synonyms));
        AddDetail("Antonyms", string.Join(", ", card.Antonyms));
        AddDetail("Word family", string.Join(", ", card.WordFamily ?? []));
        AddDetail("Grammar", string.Join(" · ", new[] { card.Article, card.Plural, card.Genitive, card.PartizipII, card.Praeteritum, card.AuxiliaryVerb, card.GrammarNotes }.Where(s => !string.IsNullOrWhiteSpace(s))));
        AddDetail("Prepositions", string.Join(", ", card.Prepositions));
        AddDetail("Colloquial meaning", card.ColloquialMeaning);
        AddDetail("Lemma", card.Lemma);
        AddDetail("Original", card.OriginalText);
        AddDetail("Added", card.CreatedAt.ToString("d"));
        AddDetail("Categories and tags", string.Join(", ", card.Categories.Concat(card.Tags)));
    }

    private void AddDetail(string title, string? value) // Shows a filled detail
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        Details.Add(new Label { Text = title, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0,8,0,0) });
        Details.Add(new Label { Text = value, FontSize = 17 });
    }

    private void ToggleFilters(object? sender, EventArgs e) => Filters.IsVisible = !Filters.IsVisible; // Shows practice filters
    private void FilterChanged(object? sender, EventArgs e) => Refresh(); // Updates the deck
    private void Previous(object? sender, EventArgs e) { index--; flipped = false; Render(); } // Opens previous card
    private void Forward(object? sender, EventArgs e) { index++; flipped = false; Render(); } // Opens next card
    private void Turn(object? sender, EventArgs e) { flipped = !flipped; Render(); } // Flips the card

    private void Favorite(object? sender, EventArgs e) // Saves favorite status
    {
        cards[index].IsFavorite = !cards[index].IsFavorite;
        model.SaveLibrary();
        if (Favorites.IsChecked) Refresh(); else Render();
    }
}
