using System.ComponentModel;
using ModelContextProtocol.Server;
using VocaLens.Mcp.Decks;

namespace VocaLens.Mcp.Tools;

/// <summary>The MCP tools for decks: get_decks and create_deck.</summary>
[McpServerToolType]
internal sealed class DeckTools
{
    private readonly IDeckService deckService;

    /// <summary>Creates the deck tools.</summary>
    public DeckTools(IDeckService deckService)
    {
        this.deckService = deckService;
    }

    /// <summary>Lists all decks.</summary>
    [McpServerTool(Name = "get_decks", Title = "Get VocaLens decks", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists every deck (folder) of the user's VocaLens library with id, path, parent and card counts. " +
        "The first entry is the top level \"All cards\".")]
    public string GetDecks()
    {
        return ToolJson.Serialize(deckService.GetDecks());
    }

    /// <summary>Creates a new deck.</summary>
    [McpServerTool(Name = "create_deck", Title = "Create a VocaLens deck", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates a new deck (folder). Without parentDeckId it is created at the top level. The VocaLens app must be closed.")]
    public string CreateDeck(
        [Description("Name of the new deck, at most 80 characters.")] string name,
        [Description("Id of the deck to create it in (see get_decks).")] string? parentDeckId = null)
    {
        return ToolJson.Serialize(deckService.CreateDeck(name, parentDeckId));
    }
}
