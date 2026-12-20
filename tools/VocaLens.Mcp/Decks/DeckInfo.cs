namespace VocaLens.Mcp.Decks;

/// <summary>A deck (folder in the app) as the AI sees it.</summary>
internal sealed class DeckInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Full path, e.g. "C1 / Lektionen / Lektion 01". Empty for the top level.</summary>
    public string Path { get; set; } = "";

    public string? ParentId { get; set; }

    /// <summary>Cards directly in this deck.</summary>
    public int CardCount { get; set; }

    /// <summary>Cards in this deck and all decks inside it.</summary>
    public int TotalCardCount { get; set; }

    /// <summary>True for the top level "All cards", which cannot be renamed or deleted.</summary>
    public bool IsProtected { get; set; }

    /// <summary>Always "write" in this local version: every deck belongs to the user.</summary>
    public string Access { get; set; } = "write";
}
