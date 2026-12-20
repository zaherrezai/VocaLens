namespace VocaLens.Mcp.Decks;

/// <summary>Lists and creates decks (the folders of the app).</summary>
internal interface IDeckService
{
    /// <summary>Returns every deck with its id, path and card counts.</summary>
    List<DeckInfo> GetDecks();

    /// <summary>Creates a deck inside the parent deck (top level when no parent is given).</summary>
    DeckInfo CreateDeck(string name, string? parentDeckId);
}
