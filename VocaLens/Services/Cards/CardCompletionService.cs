using VocaLens.Models;
using VocaLens.Services.Ai;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Storage;
using VocaLens.Services.Translation;
using static VocaLens.Services.CardResponse;

namespace VocaLens.Services.Cards;

/// <summary>
/// Fills cards with meaning, definition, examples and grammar.
/// Order: offline dictionary, then the online AI provider (or Ollama when it is chosen), then local translation.
/// </summary>
internal interface ICardCompletionService
{
    /// <summary>Completes a batch of cards. Progress is written to each card's status and to the app status line.</summary>
    /// <param name="cards">The cards to complete.</param>
    /// <param name="pair">Source and target language.</param>
    /// <param name="context">Text around the words (the scanned page), sent to the AI for better meanings. Can be empty.</param>
    /// <param name="token">Cancels the work when the user presses Cancel.</param>
    Task CompleteCardsAsync(Card[] cards, LanguagePair pair, string context, CancellationToken token);

    /// <summary>Step 1 only: fills the cards from the offline dictionary and marks German words that were not found.</summary>
    Task FillFromDictionaryAsync(Card[] cards, LanguagePair pair, CancellationToken token);

    /// <summary>Steps 2 and 3: fills what is still missing with online AI, Ollama or the local translator.</summary>
    /// <param name="cards">Cards that were already checked in the dictionary.</param>
    /// <param name="pair">Source and target language.</param>
    /// <param name="context">Text around the words, sent to the AI. Can be empty.</param>
    /// <param name="token">Cancels the work.</param>
    Task CompleteWithAiAsync(Card[] cards, LanguagePair pair, string context, CancellationToken token);

    /// <summary>Tries again to complete a saved card that is still missing information. Returns true when it is complete now.</summary>
    Task<bool> RetryCardAsync(Card card);

    /// <summary>Opens or creates the card for a related word (for example a synonym) and puts it in a folder.</summary>
    Task<Card?> CreateRelatedCardAsync(Card parent, string text, Guid? folderId);
}

/// <inheritdoc cref="ICardCompletionService"/>
internal sealed class CardCompletionService(
    IAppStatus status,
    IAiProviderSettings aiSettings,
    ICardLibrary library,
    DictionaryCardEnrichment dictionaryFields,
    IOfflineTranslation offlineTranslation) : ICardCompletionService
{
    /// <inheritdoc/>
    public async Task CompleteCardsAsync(Card[] cards, LanguagePair pair, string context, CancellationToken token)
    {
        await FillFromDictionaryAsync(cards, pair, token);
        await CompleteWithAiAsync(cards, pair, context, token);
    }

    /// <inheritdoc/>
    public async Task CompleteWithAiAsync(Card[] cards, LanguagePair pair, string context, CancellationToken token)
    {
        var translator = offlineTranslation.ForCards(pair);
        bool useOllama = translator?.Id == "ollama" && translator.Supports(pair);
        var onlineCards = cards.Where(card => !useOllama && (card.NeedsOnlineFields || card.DictionaryEntryMissing)).ToArray();
        string? onlineFailure = await CompleteOnlineAsync(onlineCards, pair, context, token);

        if (useOllama && !await translator!.IsAvailableAsync(pair, token))
        {
            status.Message = UiLanguage.Get("The selected Ollama model is unavailable.");
            foreach (var card in cards) card.GenerationStatus = $"{status.Message} · {card.CardTitle}";
            return;
        }
        await CompleteOfflineAsync(cards, onlineCards, pair, context, translator, useOllama, token);
        ShowSummary(cards, onlineCards.Length, onlineFailure);
    }

    /// <inheritdoc/>
    public async Task<bool> RetryCardAsync(Card card)
    {
        if (!card.NeedsEnrichment || status.TryStartWork() is not { } token) return false;
        try
        {
            var pair = new LanguagePair(card.SourceLanguage, card.TranslationLanguage);
            await CompleteCardsAsync([card], pair, "", token);
            return !card.NeedsEnrichment;
        }
        finally
        {
            Save();
            status.FinishWork();
        }
    }

    /// <inheritdoc/>
    public async Task<Card?> CreateRelatedCardAsync(Card parent, string text, Guid? folderId)
    {
        if (status.TryStartWork() is not { } token) return null;
        try
        {
            var pair = new LanguagePair(parent.SourceLanguage, parent.TranslationLanguage);
            var related = library.Cards.FirstOrDefault(card => CardIdentity.Matches(card, CardType.Word,
                pair.SourceLanguage, pair.TargetLanguage, text)) ?? new Card(CardType.Word, text, [])
            {
                SourceLanguage = pair.SourceLanguage, TranslationLanguage = pair.TargetLanguage
            };
            if (folderId is { } folder) library.AddCard(related, folder);
            else if (!library.Cards.Contains(related)) library.AddCard(related, CardFolder.RootId);
            if (related.NeedsEnrichment) await CompleteCardsAsync([related], pair, "", token);
            return related;
        }
        finally
        {
            Save();
            status.FinishWork();
        }
    }

    /// <inheritdoc/>
    public async Task FillFromDictionaryAsync(Card[] cards, LanguagePair pair, CancellationToken token)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var card = cards[i];
            ShowCardStatus(card, $"{UiLanguage.Get("Checking dictionary")} · {card.CardTitle} ({i + 1}/{cards.Length})");
            bool found = false;
            try { found = await dictionaryFields.FillAsync(card, token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            if (pair.SourceLanguage == "de" && card.CardType == CardType.Word)
            {
                card.DictionaryEntryMissing = !found;
                if (!found)
                    ShowCardStatus(card, $"{UiLanguage.Get("Not found in dictionary; sending to AI")} · {card.CardTitle}");
                else
                    card.GenerationStatus = $"{UiLanguage.Get("Dictionary entry found")} · {card.CardTitle}";
            }
            else if (!found && card.CardType == CardType.Phrase)
            {
                card.GenerationStatus = $"{UiLanguage.Get("Not found in dictionary; sending to AI")} · {card.CardTitle}";
            }
        }
    }

    /// <summary>Step 2: asks the online AI provider for each card. Returns the first error message, or null.</summary>
    private async Task<string?> CompleteOnlineAsync(Card[] cards, LanguagePair pair, string context, CancellationToken token)
    {
        string? firstFailure = null;
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            ShowCardStatus(card, $"{UiLanguage.Get("AI is processing")} · {card.CardTitle} ({i + 1}/{cards.Length})");
            string? failure = await AskOnlineProviderAsync([card], pair, context, token);
            if (failure != null)
            {
                firstFailure ??= failure;
                card.GenerationStatus = $"{UiLanguage.Get("AI could not complete this card")} · {card.CardTitle}";
            }
            else if (!card.NeedsEnrichment)
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} ({i + 1}/{cards.Length})";
            else if (card.DictionaryEntryMissing && !card.NeedsOnlineFields)
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} · {UiLanguage.Get("Not found in dictionary")}";
            else
                card.GenerationStatus = $"{UiLanguage.Get("Card is incomplete; edit or retry")} · {card.CardTitle}";
            status.Message = card.GenerationStatus;
        }
        return firstFailure;
    }

    /// <summary>Step 3: fills what is still missing with the local translator (ML Kit or Ollama) and translates dictionary fields.</summary>
    private async Task CompleteOfflineAsync(Card[] cards, Card[] onlineCards, LanguagePair pair, string context,
        ILocalTranslator? translator, bool useOllama, CancellationToken token)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var card = cards[i];
            bool usesLocalModel = translator is ILocalCardDetailsProvider;
            if (usesLocalModel)
                ShowCardStatus(card, $"{UiLanguage.Get("AI is processing")} · {card.CardTitle} ({i + 1}/{cards.Length})");
            // 1. Words the dictionary does not know: the local model writes meaning, definition and examples.
            await FillLocalDetailsAsync(card, pair, context, translator, token);
            // 2. A local AI model translates the title, definition and examples together, in one call.
            if (translator is ILocalBatchTranslator batchTranslator)
                await DictionaryCardEnrichment.TranslateFieldsTogetherAsync(card, batchTranslator, token);
            // 3. Whatever is still missing is translated one by one (ML Kit, or a model answer that could not be read).
            await TranslateTitleAsync(card, pair, translator, token);
            await DictionaryCardEnrichment.TranslateFieldsAsync(card, translator, token);

            bool askedOnline = onlineCards.Contains(card);
            if (!card.NeedsEnrichment && (string.IsNullOrWhiteSpace(card.GenerationStatus) || useOllama))
                card.GenerationStatus = $"{UiLanguage.Get("Card is complete")} · {card.CardTitle}" +
                    (card.DictionaryEntryMissing ? $" · {UiLanguage.Get("Not found in dictionary")}" : "");
            else if (card.DictionaryEntryMissing && !card.NeedsOnlineFields && useOllama)
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} · {UiLanguage.Get("Not found in dictionary")}";
            else if (card.NeedsEnrichment && !askedOnline)
                card.GenerationStatus = $"{UiLanguage.Get("Card is incomplete; edit or retry")} · {card.CardTitle}";
            if (useOllama || !askedOnline) status.Message = card.GenerationStatus ?? "";
        }
    }

    /// <summary>Writes one summary line, for example "Card generation finished · 3/4".</summary>
    private void ShowSummary(Card[] cards, int onlineCount, string? onlineFailure)
    {
        int translated = cards.Count(card => !string.IsNullOrWhiteSpace(card.Translation));
        int translationOnly = cards.Count(card => !string.IsNullOrWhiteSpace(card.Translation) && !card.HasLearningDetails);
        int complete = cards.Count(card => !card.NeedsOnlineFields);
        string message = onlineFailure == null && onlineCount > 0
            ? $"{UiLanguage.Get("Cards completed online")} · {complete}/{cards.Length}"
            : $"{UiLanguage.Get("Card generation finished")} · {complete}/{cards.Length}";
        if (onlineFailure != null) message = $"{onlineFailure} · {message}";
        if (translationOnly > 0) message += $" · {UiLanguage.Get("Translation only")} {translationOnly}";
        if (translated < cards.Length) message += $" · {UiLanguage.Get("Some cards need a translation")}";
        status.Message = message;
    }

    /// <summary>Sends cards to the chosen online provider and merges the answer. Returns an error message, or null on success.</summary>
    private async Task<string?> AskOnlineProviderAsync(Card[] cards, LanguagePair pair, string context,
        CancellationToken token)
    {
        try
        {
            string providerName = aiSettings.SelectedProvider;
            var (provider, problem) = await aiSettings.GetReadyProviderAsync();
            if (provider == null) return problem;
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
                return UiLanguage.Get("No internet connection");

            var prompt = CardProviderClient.CreatePrompt(context, cards, pair.SourceLanguage, pair.TargetLanguage);
            var client = new CardProviderClient(providerName, prompt, cards.Select(card => card.Id).ToArray(), progress =>
            {
                string current = $"{string.Join(", ", cards.Select(card => card.CardTitle))} · {progress}";
                status.Message = current;
                foreach (var card in cards) card.GenerationStatus = current;
            });
            using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeLimit.CancelAfter(TimeSpan.FromSeconds(30));
            string responseText = await client.SendAsync(provider, timeLimit.Token);
            token.ThrowIfCancellationRequested();

            string json = providerName == AiProviderSettings.Gemini ? ReadGeminiText(responseText) : ReadOpenAiText(responseText);
            MergeCards(json, cards, providerName);
            foreach (var card in cards) card.TranslationLanguage = pair.TargetLanguage;
            aiSettings.LastResponse = json;
            return null;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return UiLanguage.Get("Online request timed out");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            return UiLanguage.Get("Online request failed");
        }
    }

    /// <summary>Translates the card title with the local translator when the card has no translation yet.</summary>
    private static async Task TranslateTitleAsync(Card card, LanguagePair pair, ILocalTranslator? translator,
        CancellationToken token)
    {
        if (translator == null || !string.IsNullOrWhiteSpace(card.Translation)) return;
        try
        {
            if (!await translator.IsAvailableAsync(pair, token)) return;
            var result = await translator.TranslateAsync(new(card.CardTitle, pair), token);
            if (!string.IsNullOrWhiteSpace(result.Text)) card.Translation = result.Text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    /// <summary>Asks a local model that can write details (Ollama) for a missing definition and examples.</summary>
    private static async Task FillLocalDetailsAsync(Card card, LanguagePair pair, string context,
        ILocalTranslator? translator, CancellationToken token)
    {
        bool needsDefinition = string.IsNullOrWhiteSpace(card.Definition);
        bool needsExamples = card.NeedsExamples;
        // Cards from the dictionary get their meaning from the faster list translation in step 2.
        bool needsTranslation = string.IsNullOrWhiteSpace(card.Translation) && card.DictionaryEntryMissing;
        if (translator is not ILocalCardDetailsProvider generator || (!needsDefinition && !needsExamples && !needsTranslation))
            return;

        LocalCardDetails? details;
        try
        {
            details = await generator.GenerateDetailsAsync(new(pair, card.DisplayText,
                card.CardType == CardType.Phrase, context, card.Definition, needsExamples, needsTranslation), token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return;
        }

        token.ThrowIfCancellationRequested();
        if (details == null) return;
        FillGrammarAndMeaning(card, details);
        if (needsDefinition && !string.IsNullOrWhiteSpace(details.Definition))
        {
            card.Definition = details.Definition.Trim();
            card.DefinitionLanguage = pair.SourceLanguage;
        }
        if (!needsExamples || details.Examples == null) return;
        card.DictionaryExamples = details.Examples.Where(example => !string.IsNullOrWhiteSpace(example?.Text))
            .DistinctBy(example => example.Text!.Trim(), StringComparer.OrdinalIgnoreCase).Take(3)
            .Select(example =>
            {
                string text = example.Text!.Trim();
                string? translated = Clean(example.Translation);
                return new DictionaryExample(text, translated, pair.SourceLanguage,
                    translated == null ? null : pair.TargetLanguage,
                    EnglishTranslation: pair.SourceLanguage == "en" ? text : pair.TargetLanguage == "en" ? translated : null,
                    GeneratedLocally: true);
            }).ToList();

        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>
    /// Writes the meaning, part of speech, article and plural from the on-device model into the card,
    /// but only into fields that are still empty. Ollama does not send these values.
    /// </summary>
    private static void FillGrammarAndMeaning(Card card, LocalCardDetails details)
    {
        if (string.IsNullOrWhiteSpace(card.Translation) && !string.IsNullOrWhiteSpace(details.Translation))
            card.Translation = details.Translation.Trim();
        if (string.IsNullOrWhiteSpace(card.PartOfSpeech) && !string.IsNullOrWhiteSpace(details.PartOfSpeech))
            card.PartOfSpeech = CardGrammar.Normalize(details.PartOfSpeech);
        if (string.IsNullOrWhiteSpace(card.Article) && !string.IsNullOrWhiteSpace(details.Article))
            card.Article = details.Article;
        if (string.IsNullOrWhiteSpace(card.Plural) && !string.IsNullOrWhiteSpace(details.Plural))
            card.Plural = details.Plural;
    }

    /// <summary>Shows a status on the card and in the app status line.</summary>
    private void ShowCardStatus(Card card, string text)
    {
        card.GenerationStatus = text;
        status.Message = text;
    }

    private void Save()
    {
        if (!library.TrySave()) status.Message = UiLanguage.Get("Could not save cards on this device.");
    }
}
