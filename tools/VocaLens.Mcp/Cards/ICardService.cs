namespace VocaLens.Mcp.Cards;

/// <summary>Reads, creates, changes and deletes cards in the local library.</summary>
internal interface ICardService
{
    /// <summary>Finds cards and returns one page with the requested fields.</summary>
    GetCardsResult GetCards(GetCardsRequest request);

    /// <summary>Creates cards in one deck. Words that already exist are skipped unless duplicates are allowed.</summary>
    CreateCardsResult CreateCards(List<CardInput> cards, string? deckId, bool allowDuplicates);

    /// <summary>Changes only the given fields of each card. Nothing is saved if any update is invalid.</summary>
    UpdateCardsResult UpdateCards(List<CardUpdate> updates);

    /// <summary>Checks that every card exists and has the expected version, and returns them for a preview.</summary>
    List<CardReference> CheckCardsToDelete(List<CardToDelete> cards);

    /// <summary>Deletes the cards. Nothing is deleted if any card is missing or changed.</summary>
    DeleteCardsResult DeleteCards(List<CardToDelete> cards);
}
