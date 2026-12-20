using ModelContextProtocol;
using VocaLens.Mcp.Storage;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Cards;

/// <inheritdoc cref="ICardService"/>
internal sealed class CardService : ICardService
{
    /// <summary>Cards per page when the AI does not say.</summary>
    internal const int DefaultPageSize = 50;

    /// <summary>Most cards per page.</summary>
    internal const int MaxPageSize = 100;

    /// <summary>Most cards in one create, update or delete call.</summary>
    internal const int MaxBatchSize = 50;

    /// <summary>A page stops early when its JSON would be longer than this, so answers stay small.</summary>
    internal const int MaxPageCharacters = 120_000;

    private readonly ILibraryAccess libraryAccess;
    private readonly ICardFields fields;

    /// <summary>Creates the card service.</summary>
    public CardService(ILibraryAccess libraryAccess, ICardFields fields)
    {
        this.libraryAccess = libraryAccess;
        this.fields = fields;
    }

    /// <inheritdoc/>
    public GetCardsResult GetCards(GetCardsRequest request)
    {
        List<string> fieldNames = CheckFieldNames(request.Fields);
        CheckFilter(request.Filter);
        int limit = Math.Clamp(request.Limit, 1, MaxPageSize);
        int offset = ParseCursor(request.Cursor);

        ICardLibrary library = libraryAccess.OpenForReading();
        List<Card> matches = FindCards(library, request);

        var result = new GetCardsResult { TotalMatches = matches.Count };
        int usedCharacters = 0;
        int index = offset;
        while (index < matches.Count && result.Cards.Count < limit)
        {
            Dictionary<string, object?> cardValues = ReadCard(library, matches[index], fieldNames);
            int size = ToolJson.Serialize(cardValues).Length;
            if (result.Cards.Count > 0 && usedCharacters + size > MaxPageCharacters)
            {
                break;
            }
            result.Cards.Add(cardValues);
            usedCharacters += size;
            index++;
        }

        if (index < matches.Count)
        {
            result.NextCursor = index.ToString();
        }
        return result;
    }

    /// <inheritdoc/>
    public CreateCardsResult CreateCards(List<CardInput> cards, string? deckId, bool allowDuplicates)
    {
        CheckBatchSize(cards.Count);
        var problems = new List<string>();
        for (int i = 0; i < cards.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(cards[i].Word))
            {
                problems.Add($"Card {i + 1}: word is required.");
            }
            foreach (string problem in fields.Validate(cards[i]))
            {
                problems.Add($"Card {i + 1}: {problem}");
            }
        }
        ThrowIfAny(problems);

        using LibraryWriteSession session = libraryAccess.OpenForWriting();
        ICardLibrary library = session.Library;
        CardFolder deck = FindDeck(library, deckId);

        var result = new CreateCardsResult { DeckId = deck.Id.ToString(), BackupFile = session.BackupFile };
        foreach (CardInput input in cards)
        {
            string word = input.Word!.Trim();
            CardType type = ChooseCardType(input.CardType, word);
            string source = input.SourceLanguage?.Trim().ToLowerInvariant() ?? "de";
            string target = input.TranslationLanguage?.Trim().ToLowerInvariant() ?? "fa";

            Card? existing = library.Cards.FirstOrDefault(card => CardIdentity.Matches(card, type, source, target, word));
            if (existing != null && !allowDuplicates)
            {
                result.SkippedDuplicates.Add(new SkippedDuplicate
                {
                    Word = word,
                    ExistingCardId = existing.Id.ToString(),
                    ExistingVersion = fields.Version(existing)
                });
                continue;
            }

            var card = new Card(type, word, Array.Empty<int>());
            card.SourceLanguage = source;
            card.TranslationLanguage = target;
            input.Word = null; // The word is already the card's original text.
            fields.Apply(card, input);
            library.AddCard(card, deck.Id);
            result.Created.Add(ToReference(card));
        }

        if (result.Created.Count > 0)
        {
            session.Save();
        }
        return result;
    }

    /// <inheritdoc/>
    public UpdateCardsResult UpdateCards(List<CardUpdate> updates)
    {
        CheckBatchSize(updates.Count);

        using LibraryWriteSession session = libraryAccess.OpenForWriting();
        ICardLibrary library = session.Library;

        // First check everything, so a bad entry never leaves half of the batch saved.
        var problems = new List<string>();
        var cards = new List<Card>();
        var targetDecks = new List<CardFolder?>();
        foreach (CardUpdate update in updates)
        {
            string label = $"Card {update.CardId}";
            Card? card = FindCard(library, update.CardId);
            cards.Add(card!);
            targetDecks.Add(null);
            if (card == null)
            {
                problems.Add($"{label}: not found.");
                continue;
            }
            if (fields.Version(card) != update.ExpectedVersion)
            {
                problems.Add($"{label}: it changed since you read it (version is now {fields.Version(card)}). Read it again with get_cards.");
            }
            if (update.Changes == null && (update.ClearFields == null || update.ClearFields.Count == 0) && update.MoveToDeckId == null)
            {
                problems.Add($"{label}: nothing to change.");
            }
            if (update.Changes != null)
            {
                if (update.Changes.CardType != null)
                {
                    problems.Add($"{label}: cardType can only be set when a card is created.");
                }
                foreach (string problem in fields.Validate(update.Changes))
                {
                    problems.Add($"{label}: {problem}");
                }
            }
            foreach (string field in update.ClearFields ?? new List<string>())
            {
                if (!fields.ClearableFields.Contains(field))
                {
                    problems.Add($"{label}: \"{field}\" cannot be cleared. Clearable fields: {string.Join(", ", fields.ClearableFields)}.");
                }
            }
            if (update.MoveToDeckId != null)
            {
                CardFolder? deck = TryFindDeck(library, update.MoveToDeckId);
                if (deck == null)
                {
                    problems.Add($"{label}: deck {update.MoveToDeckId} not found. Use get_decks.");
                }
                targetDecks[targetDecks.Count - 1] = deck;
            }
        }
        ThrowIfAny(problems);

        var result = new UpdateCardsResult { BackupFile = session.BackupFile };
        for (int i = 0; i < updates.Count; i++)
        {
            Card card = cards[i];
            if (updates[i].Changes != null)
            {
                fields.Apply(card, updates[i].Changes!);
            }
            foreach (string field in updates[i].ClearFields ?? new List<string>())
            {
                fields.Clear(card, field);
            }
            if (targetDecks[i] != null)
            {
                MoveCard(library, card, targetDecks[i]!);
            }
            card.HasManualEdits = true;
        }

        session.Save();
        foreach (Card card in cards.Distinct())
        {
            result.Updated.Add(ToReference(card));
        }
        return result;
    }

    /// <inheritdoc/>
    public List<CardReference> CheckCardsToDelete(List<CardToDelete> cards)
    {
        CheckBatchSize(cards.Count);
        ICardLibrary library = libraryAccess.OpenForReading();
        List<Card> found = FindCardsToDelete(library, cards);
        return found.Select(ToReference).ToList();
    }

    /// <inheritdoc/>
    public DeleteCardsResult DeleteCards(List<CardToDelete> cards)
    {
        CheckBatchSize(cards.Count);
        using LibraryWriteSession session = libraryAccess.OpenForWriting();
        List<Card> found = FindCardsToDelete(session.Library, cards);

        var result = new DeleteCardsResult
        {
            Status = "deleted",
            BackupFile = session.BackupFile,
            Cards = found.Select(ToReference).ToList(),
            Message = $"{found.Count} card(s) deleted. They can be restored from the backup file."
        };
        session.Library.DeleteCards(found);
        session.Save();
        return result;
    }

    private List<Card> FindCardsToDelete(ICardLibrary library, List<CardToDelete> cards)
    {
        var problems = new List<string>();
        var found = new List<Card>();
        foreach (CardToDelete entry in cards)
        {
            Card? card = FindCard(library, entry.CardId);
            if (card == null)
            {
                problems.Add($"Card {entry.CardId}: not found.");
            }
            else if (fields.Version(card) != entry.ExpectedVersion)
            {
                problems.Add($"Card {entry.CardId}: it changed since you read it. Read it again with get_cards.");
            }
            else if (!found.Contains(card))
            {
                found.Add(card);
            }
        }
        ThrowIfAny(problems);
        return found;
    }

    private List<Card> FindCards(ICardLibrary library, GetCardsRequest request)
    {
        IEnumerable<Card> cards;
        if (!string.IsNullOrWhiteSpace(request.DeckId))
        {
            CardFolder deck = FindDeck(library, request.DeckId);
            cards = deck.IsRoot && request.IncludeSubdecks
                ? library.Cards.OrderBy(card => card.CreatedAt)
                : library.CardsIn(deck.Id, request.IncludeSubdecks);
        }
        else
        {
            cards = library.Cards.OrderBy(card => card.CreatedAt);
        }

        if (request.CardIds != null && request.CardIds.Count > 0)
        {
            var wanted = new HashSet<string>(request.CardIds.Select(NormalizeId));
            cards = cards.Where(card => wanted.Contains(card.Id.ToString()));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string search = request.Search.Trim();
            cards = cards.Where(card => MatchesSearch(card, search));
        }

        if (request.Filter != null)
        {
            cards = cards.Where(card => MatchesFilter(card, request.Filter));
        }

        return cards.ToList();
    }

    private static bool MatchesSearch(Card card, string search)
    {
        var texts = new List<string?>
        {
            card.OriginalText, card.CorrectedText, card.Lemma, card.Translation,
            card.Definition, card.DefinitionTranslation, card.ColloquialMeaning
        };
        texts.AddRange(card.Tags);
        return texts.Any(text => text != null && text.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    private bool MatchesFilter(Card card, CardFilter filter)
    {
        if (filter.PartOfSpeech != null &&
            !string.Equals(card.PartOfSpeech, filter.PartOfSpeech.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (filter.CardType != null && (string)fields.Read(card, "cardType")! != filter.CardType.Trim().ToLowerInvariant())
        {
            return false;
        }
        if (filter.Separable != null && IsSeparable(card) != filter.Separable.Value)
        {
            return false;
        }
        if (filter.IsFavorite != null && card.IsFavorite != filter.IsFavorite.Value)
        {
            return false;
        }
        if (filter.IsUrgent != null && card.IsUrgent != filter.IsUrgent.Value)
        {
            return false;
        }
        if (filter.NeedsAttention != null && card.NeedsAttention != filter.NeedsAttention.Value)
        {
            return false;
        }
        if (filter.Tag != null && !card.Tags.Any(tag => string.Equals(tag, filter.Tag.Trim(), StringComparison.CurrentCultureIgnoreCase)))
        {
            return false;
        }
        foreach (string field in filter.MissingFields ?? new List<string>())
        {
            if (!fields.IsEmpty(card, field))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The app writes "trennbar: auf·geben" into the grammar notes of separable verbs.</summary>
    private static bool IsSeparable(Card card)
    {
        string notes = (card.GrammarNotes ?? "").ToLowerInvariant();
        bool notSeparable = notes.Contains("untrennbar") || notes.Contains("nicht trennbar");
        return notes.Contains("trennbar") && !notSeparable;
    }

    private Dictionary<string, object?> ReadCard(ICardLibrary library, Card card, List<string> fieldNames)
    {
        var values = new Dictionary<string, object?>();
        foreach (string field in fieldNames)
        {
            if (field == "deckIds")
            {
                values[field] = library.FoldersContaining(card).Select(folder => folder.Id.ToString()).ToList();
            }
            else
            {
                values[field] = fields.Read(card, field);
            }
        }
        return values;
    }

    /// <summary>Returns the requested field names with id and version always first.</summary>
    private List<string> CheckFieldNames(List<string>? requested)
    {
        if (requested == null || requested.Count == 0)
        {
            return fields.ReadableFields.ToList();
        }

        var unknown = requested.Where(field => !fields.ReadableFields.Contains(field)).ToList();
        if (unknown.Count > 0)
        {
            throw new McpException($"Unknown field(s): {string.Join(", ", unknown)}. Known fields: {string.Join(", ", fields.ReadableFields)}.");
        }

        var result = new List<string> { "id", "version" };
        foreach (string field in requested)
        {
            if (!result.Contains(field))
            {
                result.Add(field);
            }
        }
        return result;
    }

    private void CheckFilter(CardFilter? filter)
    {
        if (filter?.MissingFields == null)
        {
            return;
        }
        foreach (string field in filter.MissingFields)
        {
            if (field != "anyExample" && (!fields.ReadableFields.Contains(field) || field == "deckIds"))
            {
                throw new McpException($"missingFields: unknown field \"{field}\".");
            }
        }
    }

    private static int ParseCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return 0;
        }
        if (!int.TryParse(cursor, out int offset) || offset < 0)
        {
            throw new McpException("Invalid cursor. Use the nextCursor value from the previous answer.");
        }
        return offset;
    }

    private static CardType ChooseCardType(string? requested, string word)
    {
        if (requested == "phrase")
        {
            return CardType.Phrase;
        }
        if (requested == "word")
        {
            return CardType.Word;
        }
        // The app's own rule: text with a space is a phrase.
        return word.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word;
    }

    private static void MoveCard(ICardLibrary library, Card card, CardFolder target)
    {
        library.LinkCard(card, target.Id);
        foreach (CardFolder folder in library.FoldersContaining(card).ToList())
        {
            if (folder.Id != target.Id)
            {
                library.UnlinkCard(card, folder.Id);
            }
        }
    }

    private static Card? FindCard(ICardLibrary library, string cardId)
    {
        string id = NormalizeId(cardId);
        return library.Cards.FirstOrDefault(card => card.Id.ToString() == id);
    }

    /// <summary>Finds a deck; an empty id means the top level ("All cards").</summary>
    internal static CardFolder FindDeck(ICardLibrary library, string? deckId)
    {
        CardFolder? deck = TryFindDeck(library, deckId);
        if (deck == null)
        {
            throw new McpException($"Deck {deckId} not found. Use get_decks to see the deck ids.");
        }
        return deck;
    }

    private static CardFolder? TryFindDeck(ICardLibrary library, string? deckId)
    {
        if (string.IsNullOrWhiteSpace(deckId) || deckId.Trim().Equals("root", StringComparison.OrdinalIgnoreCase))
        {
            return library.Root;
        }
        if (!Guid.TryParse(deckId, out Guid id))
        {
            return null;
        }
        return library.FindFolder(id);
    }

    /// <summary>Accepts ids with or without dashes and in any letter case.</summary>
    private static string NormalizeId(string id)
    {
        return Guid.TryParse(id, out Guid parsed) ? parsed.ToString() : id.Trim();
    }

    private CardReference ToReference(Card card)
    {
        return new CardReference { CardId = card.Id.ToString(), Version = fields.Version(card), Word = card.DisplayText };
    }

    private static void CheckBatchSize(int count)
    {
        if (count == 0)
        {
            throw new McpException("The list is empty. Send at least one card.");
        }
        if (count > MaxBatchSize)
        {
            throw new McpException($"At most {MaxBatchSize} cards per call. Split the list into smaller calls.");
        }
    }

    private static void ThrowIfAny(List<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new McpException("Nothing was changed. Problems:\n- " + string.Join("\n- ", problems));
        }
    }
}
