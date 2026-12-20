namespace VocaLens.Mcp.Tools;

/// <summary>Longer texts shown to the AI app.</summary>
internal static class ToolTexts
{
    /// <summary>General instructions the AI app reads when it connects.</summary>
    internal const string ServerInstructions =
        "VocaLens is the user's German vocabulary app (German to Persian flashcards). " +
        "These tools read and change the card library on this computer. " +
        "Decks are the app's folders; use get_decks for their ids. " +
        "Always read a card with get_cards before changing it and pass its version as expectedVersion. " +
        "Changing or deleting needs the VocaLens app to be closed; reading works any time. " +
        "Write Persian meanings and translations in natural Persian. Do not invent grammar data you are unsure about. " +
        "Never delete cards unless the user clearly asked for it.";
}
