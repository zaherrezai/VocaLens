using VocaLens.Services;
using VocaLens.Services.Translation;

namespace VocaLens.ViewModels;

/// <summary>
/// Cards open as soon as the local dictionary has been checked. Translation, meanings and examples from local or
/// online AI are added here afterwards, one card at a time, without blocking the rest of the app. Red cards
/// (words the dictionary could not find) are retried when the app starts and after the AI settings change.
/// </summary>
internal partial class ScannerViewModel
{
    private readonly List<(CardDraft Card, string Context)> aiQueue = [];
    private bool aiQueueRunning;

    /// <summary>Raised on the UI thread when background AI changed a card, so open views can redraw it.</summary>
    internal event Action<CardDraft>? CardUpdated;

    internal bool IsWaitingForAi(CardDraft card) => aiQueue.Any(entry => entry.Card == card);

    internal void QueueForAi(IEnumerable<CardDraft> cards, string context = "")
    {
        foreach (var card in cards)
        {
            if (aiQueue.Any(entry => entry.Card == card)) continue;
            aiQueue.Add((card, context));
            card.GenerationStatus = $"{UiLanguage.Get("Waiting for AI")} · {card.CardTitle}";
        }
        if (!aiQueueRunning && aiQueue.Count > 0) _ = RunAiQueueAsync();
    }

    /// <summary>Sends every red card to AI again, for example after Ollama or an API key became available.</summary>
    internal void RetryRedCards()
    {
        var red = Library.Where(card => card.NeedsAttention && !IsWaitingForAi(card)).ToArray();
        if (red.Length == 0) return;
        _ = QueueIfAiAvailableAsync(red);
    }

    private async Task QueueIfAiAvailableAsync(CardDraft[] cards)
    {
        var ready = new List<CardDraft>();
        foreach (var group in cards.GroupBy(card => new LanguagePair(card.SourceLanguage, card.TranslationLanguage)))
            if (await HasAiAsync(group.Key)) ready.AddRange(group);
        if (ready.Count > 0) QueueForAi(ready);
    }

    private async Task<bool> HasAiAsync(LanguagePair pair)
    {
        try
        {
            var (provider, _) = await GetProviderSettings(ReadSettings());
            if (provider != null && Connectivity.Current.NetworkAccess == NetworkAccess.Internet) return true;
            return OfflineTranslation.ForCards(pair) is ILocalCardDetailsProvider generator &&
                await ((ILocalTranslator)generator).IsAvailableAsync(pair);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    private async Task RunAiQueueAsync()
    {
        aiQueueRunning = true;
        try
        {
            while (aiQueue.Count > 0)
            {
                var (card, context) = aiQueue[0];
                try
                {
                    if (!Library.Contains(card) || !card.NeedsEnrichment)
                    {
                        if (Library.Contains(card) && !card.NeedsEnrichment)
                            card.GenerationStatus = $"{UiLanguage.Get("Card is complete")} · {card.CardTitle}";
                        continue;
                    }
                    card.GenerationStatus = $"{UiLanguage.Get("AI is processing")} · {card.CardTitle}";
                    CardUpdated?.Invoke(card);
                    var pair = new LanguagePair(card.SourceLanguage, card.TranslationLanguage);
                    await CompleteWithAiAsync([card], pair, context, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    card.GenerationStatus = $"{UiLanguage.Get("AI could not complete this card")} · {card.CardTitle}";
                }
                finally
                {
                    aiQueue.RemoveAt(0);
                    SaveLibrary();
                    RemoveSavedFromBasket();
                    CardUpdated?.Invoke(card);
                }
            }
        }
        finally { aiQueueRunning = false; }
    }
}
