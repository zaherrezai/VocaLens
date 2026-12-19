using VocaLens.Models;
using VocaLens.Services.Ai;
using VocaLens.Services.Storage;
using VocaLens.Services.Translation;

namespace VocaLens.Services.Cards;

/// <summary>
/// Fills cards with AI in the background, one card at a time, so new cards can open as soon as the
/// offline dictionary was checked. Red cards (words the dictionary could not find) are sent again
/// when the app starts and after the AI settings change.
/// </summary>
internal interface ICardAiQueue
{
    /// <summary>Raised on the UI thread when the queue changed a card, so an open card page can redraw it.</summary>
    event Action<Card>? CardUpdated;

    /// <summary>True while the card waits in the queue or is being filled.</summary>
    bool IsWaiting(Card card);

    /// <summary>Adds cards to the end of the queue and starts it when it is not running.</summary>
    /// <param name="cards">Cards that still miss information.</param>
    /// <param name="context">Text around the words (the scanned page), sent to the AI. Can be empty.</param>
    void Add(IEnumerable<Card> cards, string context);

    /// <summary>Sends every red card of the library to AI again, if an AI is available for its languages.</summary>
    Task RetryRedCardsAsync();
}

/// <inheritdoc cref="ICardAiQueue"/>
internal sealed class CardAiQueue : ICardAiQueue
{
    private readonly ICardCompletionService cardCompletion;
    private readonly ICardLibrary library;
    private readonly IAiProviderSettings aiSettings;
    private readonly IOfflineTranslation offlineTranslation;
    private readonly List<QueuedCard> queue = [];
    private bool isRunning;

    public CardAiQueue(ICardCompletionService cardCompletion, ICardLibrary library,
        IAiProviderSettings aiSettings, IOfflineTranslation offlineTranslation)
    {
        this.cardCompletion = cardCompletion;
        this.library = library;
        this.aiSettings = aiSettings;
        this.offlineTranslation = offlineTranslation;
    }

    /// <inheritdoc/>
    public event Action<Card>? CardUpdated;

    /// <inheritdoc/>
    public bool IsWaiting(Card card) => queue.Any(entry => entry.Card == card);

    /// <inheritdoc/>
    public void Add(IEnumerable<Card> cards, string context)
    {
        foreach (var card in cards)
        {
            if (IsWaiting(card)) continue;
            queue.Add(new QueuedCard(card, context));
            card.GenerationStatus = $"{UiLanguage.Get("Waiting for AI")} · {card.CardTitle}";
        }
        if (!isRunning && queue.Count > 0) _ = RunAsync();
    }

    /// <inheritdoc/>
    public async Task RetryRedCardsAsync()
    {
        var redCards = library.Cards.Where(card => card.NeedsAttention && !IsWaiting(card)).ToArray();
        if (redCards.Length == 0) return;

        var ready = new List<Card>();
        foreach (var group in redCards.GroupBy(card => new LanguagePair(card.SourceLanguage, card.TranslationLanguage)))
        {
            if (await HasAiAsync(group.Key)) ready.AddRange(group);
        }
        if (ready.Count > 0) Add(ready, "");
    }

    /// <summary>True when online AI (with internet) or a local AI model can fill cards for this language pair.</summary>
    private async Task<bool> HasAiAsync(LanguagePair pair)
    {
        try
        {
            var (provider, _) = await aiSettings.GetReadyProviderAsync();
            if (provider != null && Connectivity.Current.NetworkAccess == NetworkAccess.Internet) return true;

            var translator = offlineTranslation.ForCards(pair);
            if (translator is not ILocalCardDetailsProvider) return false;
            return await translator.IsAvailableAsync(pair);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    /// <summary>Fills the queued cards one after the other until the queue is empty.</summary>
    private async Task RunAsync()
    {
        isRunning = true;
        try
        {
            while (queue.Count > 0)
            {
                var entry = queue[0];
                try
                {
                    await CompleteOneAsync(entry.Card, entry.Context);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    entry.Card.GenerationStatus = $"{UiLanguage.Get("AI could not complete this card")} · {entry.Card.CardTitle}";
                }
                finally
                {
                    queue.RemoveAt(0);
                    library.TrySave();
                    CardUpdated?.Invoke(entry.Card);
                }
            }
        }
        finally
        {
            isRunning = false;
        }
    }

    /// <summary>Fills one card, unless it was deleted or is already complete.</summary>
    private async Task CompleteOneAsync(Card card, string context)
    {
        if (!library.Cards.Contains(card)) return;
        if (!card.NeedsEnrichment)
        {
            card.GenerationStatus = $"{UiLanguage.Get("Card is complete")} · {card.CardTitle}";
            return;
        }

        card.GenerationStatus = $"{UiLanguage.Get("AI is processing")} · {card.CardTitle}";
        CardUpdated?.Invoke(card);
        var pair = new LanguagePair(card.SourceLanguage, card.TranslationLanguage);
        await cardCompletion.CompleteWithAiAsync([card], pair, context, CancellationToken.None);
    }

    /// <summary>One card in the queue with the text it came from.</summary>
    private sealed record QueuedCard(Card Card, string Context);
}
