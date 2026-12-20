namespace VocaLens.Mcp.Cards;

/// <summary>
/// Short-lived confirmation codes for delete_cards when the AI app cannot show its own confirmation dialog.
/// A code only works for exactly the same cards and versions it was made for.
/// </summary>
internal interface IDeleteConfirmations
{
    /// <summary>Creates a new code for these cards.</summary>
    string Create(List<CardToDelete> cards);

    /// <summary>True when the code was made for exactly these cards and has not expired. A code works only once.</summary>
    bool TryUse(string code, List<CardToDelete> cards);
}
