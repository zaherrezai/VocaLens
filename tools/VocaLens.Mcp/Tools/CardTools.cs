using System.ComponentModel;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VocaLens.Mcp.Cards;

namespace VocaLens.Mcp.Tools;

/// <summary>The MCP tools for cards: get_cards, create_cards, update_cards and delete_cards.</summary>
[McpServerToolType]
internal sealed class CardTools
{
    private readonly ICardService cardService;
    private readonly IDeleteConfirmations deleteConfirmations;

    /// <summary>Creates the card tools.</summary>
    public CardTools(ICardService cardService, IDeleteConfirmations deleteConfirmations)
    {
        this.cardService = cardService;
        this.deleteConfirmations = deleteConfirmations;
    }

    /// <summary>Reads, searches and filters cards, one page at a time.</summary>
    [McpServerTool(Name = "get_cards", Title = "Get VocaLens cards", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads, searches and filters the user's VocaLens cards. Every card always has id and version. " +
        "Without fields, all fields are returned. Results come in pages: pass nextCursor as cursor to continue.")]
    public string GetCards(
        [Description("Only these card ids.")] List<string>? cardIds = null,
        [Description("Only cards in this deck (see get_decks).")] string? deckId = null,
        [Description("With deckId: also include cards in decks inside it. Default true.")] bool includeSubdecks = true,
        [Description("Text to look for in the word, lemma, translation, definition and tags.")] string? search = null,
        [Description("Field names to return, e.g. [\"word\",\"translation\",\"exampleSentences\"]. Default: all fields.")] List<string>? fields = null,
        [Description("Extra filters.")] CardFilter? filters = null,
        [Description("Cards per page, 1 to 100. Default 50.")] int limit = CardService.DefaultPageSize,
        [Description("nextCursor from the previous page.")] string? cursor = null)
    {
        var request = new GetCardsRequest
        {
            CardIds = cardIds,
            DeckId = deckId,
            IncludeSubdecks = includeSubdecks,
            Search = search,
            Fields = fields,
            Filter = filters,
            Limit = limit,
            Cursor = cursor
        };
        return ToolJson.Serialize(cardService.GetCards(request));
    }

    /// <summary>Creates one or more cards.</summary>
    [McpServerTool(Name = "create_cards", Title = "Create VocaLens cards", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Creates one or more cards (at most 50) in one deck. Only \"word\" is required. " +
        "A word that already exists in the same language pair is skipped and reported, so repeating a call makes no duplicates. " +
        "The VocaLens app must be closed.")]
    public string CreateCards(
        [Description("The cards to create.")] List<CardInput> cards,
        [Description("Deck to put the cards in. Default: the top level (All cards).")] string? deckId = null,
        [Description("Create the card even when the same word exists already, e.g. for a second, different meaning. Default false.")] bool allowDuplicates = false)
    {
        return ToolJson.Serialize(cardService.CreateCards(cards, deckId, allowDuplicates));
    }

    /// <summary>Changes selected fields of one or more cards.</summary>
    [McpServerTool(Name = "update_cards", Title = "Update VocaLens cards", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Changes only the given fields of one or more cards (at most 50). Fields that are not sent stay as they are. " +
        "List fields such as exampleSentences are replaced as a whole, so send the full list. " +
        "Each update needs the card's current version; if any update is invalid, nothing is saved. " +
        "The VocaLens app must be closed.")]
    public string UpdateCards(
        [Description("The changes, one entry per card.")] List<CardUpdate> updates)
    {
        return ToolJson.Serialize(cardService.UpdateCards(updates));
    }

    /// <summary>Deletes cards after the user confirmed.</summary>
    [McpServerTool(Name = "delete_cards", Title = "Delete VocaLens cards", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Deletes specific cards (at most 50), only when the user asked for it. Needs each card's id and current version. " +
        "If the AI app cannot show a confirmation dialog, the first call returns status confirmation_needed and a confirmationCode: " +
        "show the list to the user, and only after the user says yes, call again with the same cards and the confirmationCode. " +
        "A zip backup is written before deleting. The VocaLens app must be closed.")]
    public async Task<string> DeleteCards(
        McpServer server,
        [Description("The cards to delete.")] List<CardToDelete> cards,
        [Description("The code from the previous answer, only after the user confirmed.")] string? confirmationCode = null,
        CancellationToken cancellationToken = default)
    {
        List<CardReference> preview = cardService.CheckCardsToDelete(cards);

        if (server.ClientCapabilities?.Elicitation != null)
        {
            bool confirmed = await AskUserAsync(server, preview, cancellationToken);
            if (!confirmed)
            {
                return ToolJson.Serialize(new DeleteCardsResult
                {
                    Status = "cancelled",
                    Message = "The user did not confirm. Nothing was deleted.",
                    Cards = preview
                });
            }
            return ToolJson.Serialize(cardService.DeleteCards(cards));
        }

        if (string.IsNullOrWhiteSpace(confirmationCode))
        {
            return ToolJson.Serialize(new DeleteCardsResult
            {
                Status = "confirmation_needed",
                Message = "Nothing was deleted yet. Show these cards to the user and ask if they really want to delete them. " +
                    "Only if the user says yes, call delete_cards again with the same cards and this confirmationCode (valid 10 minutes).",
                Cards = preview,
                ConfirmationCode = deleteConfirmations.Create(cards)
            });
        }

        if (!deleteConfirmations.TryUse(confirmationCode, cards))
        {
            throw new ModelContextProtocol.McpException(
                "The confirmation code is wrong, expired, already used or was made for other cards. " +
                "Call delete_cards without a code to get a new one.");
        }
        return ToolJson.Serialize(cardService.DeleteCards(cards));
    }

    /// <summary>Shows a yes/no question in the AI app.</summary>
    private static async Task<bool> AskUserAsync(McpServer server, List<CardReference> cards, CancellationToken cancellationToken)
    {
        var message = new StringBuilder();
        message.AppendLine($"Delete {cards.Count} VocaLens card(s)?");
        foreach (CardReference card in cards)
        {
            message.AppendLine("• " + card.Word);
        }

        var request = new ElicitRequestParams
        {
            Message = message.ToString(),
            RequestedSchema = new ElicitRequestParams.RequestSchema
            {
                Properties =
                {
                    ["delete"] = new ElicitRequestParams.BooleanSchema
                    {
                        Title = "Delete these cards",
                        Description = "Tick to delete. A backup is made first.",
                        Default = false
                    }
                }
            }
        };

        ElicitResult answer = await server.ElicitAsync(request, cancellationToken);
        if (answer.Action != "accept" || answer.Content == null)
        {
            return false;
        }
        return answer.Content.TryGetValue("delete", out JsonElement value) && value.ValueKind == JsonValueKind.True;
    }
}
