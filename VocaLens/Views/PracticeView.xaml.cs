using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class PracticeView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly List<CardDraft> source;
    private List<CardDraft> cards = [];
    private bool ready;

    internal PracticeView(ScannerViewModel model, List<CardDraft> source) // Sets up a practice session
    {
        this.model = model;
        this.source = source;
        InitializeComponent();
        Period.ItemsSource = new[] { "All dates", "Today", "Past 7 days", "Past month", "Custom dates" };
        Weekday.ItemsSource = new[] { "Every weekday" }.Concat(Enum.GetNames<DayOfWeek>()).ToArray();
        Type.ItemsSource = new[] { "All types", "Word", "Noun", "Adjective", "Verb", "Phrase" };
        Level.ItemsSource = new[] { "All difficulties", "Easy", "Medium", "Hard" };
        Period.SelectedIndex = Weekday.SelectedIndex = Type.SelectedIndex = Level.SelectedIndex = 0;
        From.Date = DateTime.Today.AddMonths(-1);
        Through.Date = DateTime.Today;
        ready = true;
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
        if (!ready) return;
        Dates.IsVisible = Period.SelectedIndex == 4;
        var end = Dates.IsVisible ? Through.Date ?? DateTime.Today : DateTime.MaxValue;
        var include = Terms(Include.Text);
        var exclude = Terms(Exclude.Text);
        var today = DateTime.Today;
        var start = Period.SelectedIndex switch { 1 => today, 2 => today.AddDays(-6), 3 => today.AddMonths(-1), 4 => From.Date ?? today, _ => DateTime.MinValue };
        cards = source.Where(card =>
        {
            var date = card.CreatedAt.Date;
            var labels = card.Categories.Concat(card.Tags).Append(card.CardType.ToString()).Append(card.PartOfSpeech ?? "").Select(Normalize).ToHashSet();
            var type = Type.SelectedItem as string;
            return (Type.SelectedIndex <= 0 || labels.Contains(Normalize(type!))) &&
                (Level.SelectedIndex <= 0 || card.Difficulty == Level.SelectedIndex) &&
                (!Urgent.IsChecked || card.IsUrgent) && date >= start && date <= end && (Weekday.SelectedIndex <= 0 || (int)date.DayOfWeek == Weekday.SelectedIndex - 1)
                && (!Favorites.IsChecked || card.IsFavorite) && (include.Length == 0 || include.Any(labels.Contains)) && !exclude.Any(labels.Contains);
        }).Take((int)Count.Value).ToList();
        Start.IsEnabled = cards.Count > 0;
        Start.Text = $"Start practice ({cards.Count})";
    }

    private void FilterChanged(object? sender, EventArgs e) => Refresh(); // Updates matching count

    private async void Begin(object? sender, EventArgs e) // Starts the selected session
    {
        if (cards.Count > 0) await Navigation.PushAsync(new CardsView(model, cards));
    }
}
