using VocaLens.Models;

namespace VocaLens.Mcp.Cards;

/// <summary>
/// Knows the card fields the AI can see and change, and maps them to the app's <see cref="Card"/> model.
/// </summary>
internal interface ICardFields
{
    /// <summary>Every field name get_cards can return, in a fixed order.</summary>
    IReadOnlyList<string> ReadableFields { get; }

    /// <summary>Field names that may be emptied with clearFields.</summary>
    IReadOnlyList<string> ClearableFields { get; }

    /// <summary>Returns the value of one field, ready to be sent as JSON.</summary>
    object? Read(Card card, string field);

    /// <summary>True when the field has no value (null, empty text or empty list).</summary>
    bool IsEmpty(Card card, string field);

    /// <summary>Checks the input and returns a list of problems. An empty list means the input is fine.</summary>
    List<string> Validate(CardInput input);

    /// <summary>Copies every field of the input that is not null onto the card.</summary>
    void Apply(Card card, CardInput input);

    /// <summary>Empties one field.</summary>
    void Clear(Card card, string field);

    /// <summary>A short fingerprint of the card's saved content. It changes whenever the card changes.</summary>
    string Version(Card card);
}
