namespace VocaLens.Mcp.Cards;

/// <summary>The question get_cards answers.</summary>
internal sealed class GetCardsRequest
{
    public List<string>? CardIds { get; set; }
    public string? DeckId { get; set; }
    public bool IncludeSubdecks { get; set; } = true;
    public string? Search { get; set; }
    public List<string>? Fields { get; set; }
    public CardFilter? Filter { get; set; }
    public int Limit { get; set; } = CardService.DefaultPageSize;
    public string? Cursor { get; set; }
}

/// <summary>One page of cards.</summary>
internal sealed class GetCardsResult
{
    /// <summary>The cards on this page, each with the requested fields.</summary>
    public List<Dictionary<string, object?>> Cards { get; set; } = new();

    /// <summary>How many cards match in total.</summary>
    public int TotalMatches { get; set; }

    /// <summary>Pass this as cursor to get the next page. Null on the last page.</summary>
    public string? NextCursor { get; set; }
}

/// <summary>A card that was created or changed, with its new version.</summary>
internal sealed class CardReference
{
    public string CardId { get; set; } = "";
    public string Version { get; set; } = "";
    public string Word { get; set; } = "";
}

/// <summary>A card that was not created because the same word already exists.</summary>
internal sealed class SkippedDuplicate
{
    public string Word { get; set; } = "";
    public string ExistingCardId { get; set; } = "";
    public string ExistingVersion { get; set; } = "";
}

/// <summary>Answer of create_cards.</summary>
internal sealed class CreateCardsResult
{
    public List<CardReference> Created { get; set; } = new();
    public List<SkippedDuplicate> SkippedDuplicates { get; set; } = new();
    public string DeckId { get; set; } = "";
    public string? BackupFile { get; set; }
}

/// <summary>Answer of update_cards.</summary>
internal sealed class UpdateCardsResult
{
    public List<CardReference> Updated { get; set; } = new();
    public string? BackupFile { get; set; }
}

/// <summary>Answer of delete_cards.</summary>
internal sealed class DeleteCardsResult
{
    /// <summary>"deleted", "confirmation_needed" or "cancelled".</summary>
    public string Status { get; set; } = "";
    public string? Message { get; set; }
    public List<CardReference> Cards { get; set; } = new();
    public string? ConfirmationCode { get; set; }
    public string? BackupFile { get; set; }
}
