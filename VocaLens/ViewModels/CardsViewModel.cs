using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Cards;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>
/// State and actions of the card viewer: which card is shown, which side is up, and what the user
/// can do with it (favorite, priority, difficulty, edit, retry, related cards). Drawing is done by the view.
/// </summary>
internal sealed class CardsViewModel
{
    private readonly ICardLibrary library;
    private readonly IAppStatus status;
    private readonly ICardCompletionService cardCompletion;
    private readonly ICardAiQueue aiQueue;
    private readonly IDictionaryService dictionary;
    private readonly ISpeechService speech;
    private readonly List<Card> cards;
    // For library decks: every language variant of each card, so the user can switch the translation language.
    private readonly Card[][]? variants;
    private readonly HashSet<Guid> reviewedInThisSession = [];

    /// <summary>Creates the view model for a list of cards shown one at a time.</summary>
    /// <param name="library">Where cards are saved.</param>
    /// <param name="status">The shared status line.</param>
    /// <param name="cardCompletion">Completes cards that are missing information.</param>
    /// <param name="aiQueue">Fills new cards with AI in the background.</param>
    /// <param name="dictionary">Offline dictionary, used to find related words.</param>
    /// <param name="speech">Reads words aloud.</param>
    /// <param name="cards">The cards to show.</param>
    /// <param name="mode">Browse, practice or preview.</param>
    /// <param name="folderId">The folder the cards come from, if any.</param>
    /// <param name="startIndex">Which card to show first.</param>
    /// <param name="variants">Optional language variants per position; the shown card is the most complete variant.</param>
    internal CardsViewModel(ICardLibrary library, IAppStatus status, ICardCompletionService cardCompletion,
        ICardAiQueue aiQueue, IDictionaryService dictionary, ISpeechService speech, IEnumerable<Card> cards, CardsMode mode, Guid? folderId = null,
        int startIndex = 0, Card[][]? variants = null)
    {
        this.speech = speech;
        this.library = library;
        this.status = status;
        this.cardCompletion = cardCompletion;
        this.aiQueue = aiQueue;
        this.dictionary = dictionary;
        this.cards = cards.ToList();
        this.variants = variants;
        Mode = mode;
        FolderId = folderId;
        Index = Math.Clamp(startIndex, 0, Math.Max(0, this.cards.Count - 1));
        IsFlipped = mode == CardsMode.Preview;
    }

    /// <summary>Browse, practice or preview.</summary>
    internal CardsMode Mode { get; }

    /// <summary>True in a practice session.</summary>
    internal bool IsPractice => Mode == CardsMode.Practice;

    /// <summary>True for the read-only sample in the appearance settings.</summary>
    internal bool IsPreview => Mode == CardsMode.Preview;
    /// <summary>The folder the cards were opened from, if any. Related cards are created there.</summary>
    internal Guid? FolderId { get; }
    /// <summary>Position of the shown card, from 0.</summary>
    internal int Index { get; private set; }

    /// <summary>Number of cards.</summary>
    internal int Count => cards.Count;

    /// <summary>True when the back of the card is shown.</summary>
    internal bool IsFlipped { get; private set; }

    /// <summary>The shown card, or null when there are no cards.</summary>
    internal Card? CurrentCard => cards.ElementAtOrDefault(Index);

    /// <summary>The shared status line.</summary>
    internal IAppStatus Status => status;

    /// <summary>Position text, for example "3 / 20".</summary>
    internal string CounterText => CurrentCard == null ? "0 cards" : $"{Index + 1} / {Count}";

    /// <summary>True when the difficulty bar and the edit button can be used for the card.</summary>
    internal bool CanRateAndEdit(Card card) => IsPreview || IsSaved(card);

    /// <summary>All blocks for the back of the card. See <see cref="CardDetails"/>.</summary>
    internal List<CardDetail> BackDetails(Card card) => CardDetails.Back(card, FoldersAndTags(card), canCreateRelatedCards: !IsPreview);

    /// <summary>Creates the editor state for a saved card.</summary>
    internal CardEditViewModel CreateEditor(Card card) => new(card, () => SaveEditedCard(card));

    /// <summary>Reads <paramref name="text"/> aloud in the language of the shown card.</summary>
    internal Task<SpeechResult> SpeakAsync(string text, CancellationToken token) =>
        speech.SpeakAsync(text, CurrentCard?.SourceLanguage ?? "", token);

    /// <summary>True when the card is saved in the library (a preview card is not).</summary>
    internal bool IsSaved(Card card) => library.Cards.Contains(card);

    /// <summary>True when there is a card at the given offset from the current one.</summary>
    internal bool CanMove(int offset) => cards.ElementAtOrDefault(Index + offset) != null;

    /// <summary>Shows the next (+1) or previous (-1) card, front side up.</summary>
    internal bool Move(int offset)
    {
        int destination = Index + offset;
        if (destination < 0 || destination >= cards.Count) return false;
        Index = destination;
        IsFlipped = false;
        return true;
    }

    /// <summary>Turns the card. In practice mode the first look at the back counts as one review.</summary>
    internal void Flip()
    {
        IsFlipped = !IsFlipped;
        if (!IsPractice || !IsFlipped || CurrentCard is not { } card || !reviewedInThisSession.Add(card.Id)) return;
        card.ReviewCount++;
        card.LastReviewedAt = DateTimeOffset.Now;
        Save();
    }

    /// <summary>Marks or unmarks the current card as favorite and saves.</summary>
    internal void ToggleFavorite()
    {
        if (CurrentCard is not { } card) return;
        card.IsFavorite = !card.IsFavorite;
        Save();
    }

    /// <summary>Marks or unmarks the current card for priority review and saves.</summary>
    internal void ToggleUrgent()
    {
        if (CurrentCard is not { } card) return;
        card.IsUrgent = !card.IsUrgent;
        Save();
    }

    /// <summary>Saves a difficulty from 1 to 5 (0 clears it). Returns false when saving failed.</summary>
    internal bool SetDifficulty(int rating) =>
        CurrentCard is { } card && IsSaved(card) && library.TrySaveDifficulty(card, rating);

    /// <summary>Other translation languages that exist for the current card.</summary>
    internal Card[] CurrentVariants => variants?.ElementAtOrDefault(Index) is { Length: > 1 } choices ? choices : [];

    /// <summary>Shows another language variant of the current card.</summary>
    internal bool ShowVariant(Card variant)
    {
        if (!CurrentVariants.Contains(variant) || ReferenceEquals(cards[Index], variant)) return false;
        cards[Index] = variant;
        return true;
    }

    /// <summary>True when the card is saved and no card request is running.</summary>
    internal bool CanEdit(Card card) => !status.IsBusy && IsSaved(card);

    /// <summary>Saves the card after the edit page changed it.</summary>
    internal bool SaveEditedCard(Card card) => CanEdit(card) && library.TrySave();

    /// <summary>True when the retry button should be shown for the card.</summary>
    internal bool CanRetry(Card card) => !IsPreview && !IsPractice && card.NeedsEnrichment && IsSaved(card) &&
        !aiQueue.IsWaiting(card);

    /// <summary>Raised when the background AI queue changed a card, so the page can redraw it.</summary>
    internal event Action<Card>? CardUpdatedInBackground
    {
        add => aiQueue.CardUpdated += value;
        remove => aiQueue.CardUpdated -= value;
    }

    /// <summary>Asks the dictionary and AI again for a card that is still missing information.</summary>
    internal async Task RetryAsync(Card card)
    {
        if (!card.NeedsEnrichment || status.IsBusy || !IsSaved(card)) return;
        card.GenerationStatus = $"{UiLanguage.Get("Checking dictionary")} · {card.CardTitle}";
        status.Message = card.GenerationStatus;
        try
        {
            await cardCompletion.RetryCardAsync(card);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            card.GenerationStatus = $"{UiLanguage.Get("AI could not complete this card")} · {card.CardTitle}";
            status.Message = card.GenerationStatus;
        }
    }

    /// <summary>Folder names and tags of the card, for the details section.</summary>
    internal string FoldersAndTags(Card card) => string.Join(", ", library.FoldersContaining(card)
        .Where(folder => !folder.IsRoot).Select(folder => library.PathOf(folder.Id)).Concat(card.Tags));

    /// <summary>Finds the dictionary entry of a related word (synonym, antonym …), or null.</summary>
    internal async Task<DictionaryEntry?> FindRelatedEntryAsync(Card card, string word) =>
        (await dictionary.LookupAsync(new(word, card.SourceLanguage, "und", 1))).FirstOrDefault();

    /// <summary>The folder where a related card will be created: the open folder, else the first folder of the parent card.</summary>
    internal Guid RelatedCardFolder(Card parent) => FolderId is { } current && library.FindFolder(current) != null
        ? current : library.FoldersContaining(parent).FirstOrDefault()?.Id ?? CardFolder.RootId;

    /// <summary>The folder path, for example "German / Work".</summary>
    internal string FolderPath(Guid folderId) => library.PathOf(folderId);

    /// <summary>Creates or opens the card for a related word in the given folder.</summary>
    internal Task<Card?> CreateRelatedCardAsync(Card parent, string word, Guid folderId) =>
        cardCompletion.CreateRelatedCardAsync(parent, word, folderId);

    private void Save()
    {
        if (!IsPreview && !library.TrySave()) status.Message = UiLanguage.Get("Could not save cards on this device.");
    }
}

/// <summary>How the card viewer was opened.</summary>
internal enum CardsMode
{
    /// <summary>Browsing cards from the library or after creating them.</summary>
    Browse,
    /// <summary>A practice session; flipping a card counts as a review.</summary>
    Practice,
    /// <summary>A read-only sample in the appearance settings.</summary>
    Preview
}
