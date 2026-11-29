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
        speech?.Cancel();
        var card = cards.ElementAtOrDefault(index);
        BindingContext = card;
        Empty.IsVisible = card == null;
        Front.IsVisible = card != null && !flipped;
        Back.IsVisible = card != null && flipped;
        Counter.Text = card == null ? "0 cards" : $"{index + 1} / {cards.Count}";
        Prev.IsEnabled = index > 0;
        Next.IsEnabled = index + 1 < cards.Count;
        Flip.IsEnabled = Heart.IsEnabled = card != null;
        Ribbon.IsVisible = card != null && !flipped && card.IsFavorite;
        if (card == null) return;
        Sound.IsVisible = !string.IsNullOrWhiteSpace(card.Pronunciation);
        bool hasMeaning = !string.IsNullOrWhiteSpace(card.Translation);
        Meaning.Text = hasMeaning ? card.Translation : "Translation pending";
        Meaning.FontSize = hasMeaning ? 26 : 16;
        Meaning.FlowDirection = hasMeaning ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Heart.Text = card.IsFavorite ? "♥" : "♡";
        Kind.Text = string.Join(" · ", new[] { card.CardType.ToString(), card.PartOfSpeech, card.LanguageLevel }.Where(s => !string.IsNullOrWhiteSpace(s)));
        Details.Clear();
        if (!flipped) return;
        AddDetail("Definition (DE)", card.Definition);
        AddDetail("Examples", string.Join("\n", card.Examples));
        var synonyms = card.Synonyms.Where(word => !string.IsNullOrWhiteSpace(word)).Distinct().ToList();
        if (synonyms.Count > 0)
        {
            AddHeading("Synonyms");
            var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
            foreach (var word in synonyms)
            {
                var button = new Button { Text = word, CommandParameter = word, Margin = new Thickness(0, 0, 6, 4) };
                SemanticProperties.SetDescription(button, $"Listen to {word} in German");
                button.Clicked += Speak;
                row.Children.Add(button);
            }
            Details.Add(row);
        }
        AddDetail("Antonyms", string.Join(", ", card.Antonyms));
        AddDetail("Word family", string.Join(", ", card.WordFamily ?? []));
        var grammar = new[] { ("Article", card.Article), ("Plural", card.Plural), ("Genitive", card.Genitive),
            ("Partizip II", card.PartizipII), ("Präteritum", card.Praeteritum), ("Auxiliary", card.AuxiliaryVerb) };
        AddDetail("Grammar", string.Join("\n", grammar.Where(pair => !string.IsNullOrWhiteSpace(pair.Item2))
            .Select(pair => $"{pair.Item1}   {pair.Item2}").Append(card.GrammarNotes).Where(line => !string.IsNullOrWhiteSpace(line))));
        AddDetail("Prepositions", string.Join(", ", card.Prepositions));
        AddDetail("Colloquial meaning", card.ColloquialMeaning);
        AddDetail("Lemma", card.Lemma);
        if (Details.Count == 0 && !hasMeaning)
            AddDetail("Draft", "Choose Send to AI in the scanner to fill in language details for newly created cards.");
        AddDetail("Source", $"{card.OriginalText}  ·  {card.CreatedAt:d}");
        AddDetail("Categories and tags", string.Join(", ", card.Categories.Concat(card.Tags)));
    }

    private void AddDetail(string title, string? value) // Shows a filled detail
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        AddHeading(title);
        Details.Add(new Label { Text = value, FontSize = 17, LineHeight = 1.2 });
    }

    private void AddHeading(string title) // Labels a card section
    {
        Details.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#D6CAEA") });
        var heading = new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 16 };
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
            var german = locales.FirstOrDefault(locale => locale.Language.Split('-', '_')[0].Equals("de", StringComparison.OrdinalIgnoreCase));
            if (german == null)
            {
                await DisplayAlertAsync("Pronunciation", "Install a German speech voice in your device settings.", "OK");
                return;
            }
            await TextToSpeech.Default.SpeakAsync(text, new SpeechOptions { Locale = german }, request.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (!request.IsCancellationRequested)
        {
            await DisplayAlertAsync("Pronunciation", "Audio is unavailable. Check your device's German speech voice.", "OK");
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            if (speech == request) speech = null;
        }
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
