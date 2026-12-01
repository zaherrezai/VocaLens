using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class CardsView : ContentPage
{
    private readonly ScannerViewModel model;
    private List<CardDraft> cards = [];
    private int index;
    private bool flipped;
    private readonly bool practice;
    private readonly HashSet<Guid> reviewed = [];

    internal CardsView(ScannerViewModel model, IEnumerable<CardDraft> deck, bool practice = false) // Opens the selected deck
    {
        this.model = model;
        this.practice = practice;
        cards = deck.ToList();
        InitializeComponent();
        PageHeader.Attach(this, model);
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
        Meaning.Text = hasMeaning ? card.Translation : UiLanguage.Get("Translation pending");
        Meaning.FontSize = hasMeaning ? 26 : 16;
        Meaning.FlowDirection = hasMeaning && card.TranslationLanguage is "fa" or "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Heart.Text = card.IsFavorite ? "♥" : "♡";
        Kind.Text = string.Join(" · ", new[] { card.CardType.ToString(), card.PartOfSpeech, card.LanguageLevel }.Where(s => !string.IsNullOrWhiteSpace(s)));
        Details.Clear();
        if (!flipped) return;
        AddDetail("Definition", card.Definition);
        AddDetail("Examples", string.Join("\n", card.Examples));
        var synonyms = card.Synonyms.Where(word => !string.IsNullOrWhiteSpace(word)).Distinct().ToList();
        if (synonyms.Count > 0)
        {
            AddHeading("Synonyms");
            var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
            foreach (var word in synonyms)
            {
                var button = new Button { Text = word, CommandParameter = word, Margin = new Thickness(0, 0, 6, 4) };
                SemanticProperties.SetDescription(button, $"Listen to {word} in the card language");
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
        if (!card.HasLearningDetails)
        {
            AddDetail(hasMeaning ? "Translation only" : "Draft",
                UiLanguage.Get(hasMeaning ? "No definition or examples are saved for this card." : "This card has no saved translation yet."));
            if (!practice)
            {
                var complete = new Button { Text = UiLanguage.Get("Get details online") };
                complete.Clicked += async (_, _) =>
                {
                    complete.IsEnabled = false;
                    try
                    {
                        string status = await model.CompleteCardDetailsAsync(card);
                        Render();
                        await DisplayAlertAsync(UiLanguage.Get("Get details online"), status, "OK");
                    }
                    finally { complete.IsEnabled = true; }
                };
                Details.Add(complete);
            }
        }
        AddDetail("Source", $"{card.OriginalText} · {card.SourceLanguage.ToUpperInvariant()} → {card.TranslationLanguage.ToUpperInvariant()} · {card.CreatedAt:d}");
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

    private void Previous(object? sender, EventArgs e) { index--; flipped = false; Render(); } // Opens previous card
    private void Forward(object? sender, EventArgs e) { index++; flipped = false; Render(); } // Opens next card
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
}
