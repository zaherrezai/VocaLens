using VocaLens.Models;
using System.Text.RegularExpressions;

namespace VocaLens.Services;

/// <summary>Decides when two cards are "the same word", so duplicates can be grouped or reused.</summary>
internal static class CardIdentity
{
    /// <summary>Trims, collapses spaces and upper-cases text so spelling variants compare equal.</summary>
    internal static string Normalize(string text) => Regex.Replace(text.Trim().Normalize(), @"\s+", " ").ToUpperInvariant();

    /// <summary>Key for the word itself, ignoring the translation language.</summary>
    internal static (CardType Kind, string Source, string Text) WordKey(Card card) =>
        (card.CardType, card.SourceLanguage.ToLowerInvariant(), Normalize(card.DisplayText));

    /// <summary>Key for the word together with its translation language.</summary>
    internal static ((CardType Kind, string Source, string Text) Word, string Target) WordAndLanguageKey(Card card) =>
        (WordKey(card), card.TranslationLanguage.ToLowerInvariant());

    /// <summary>True when the card is for this text in this language pair.</summary>
    internal static bool Matches(Card card, CardType kind, string source, string target, string text) =>
        card.CardType == kind && card.SourceLanguage.Equals(source, StringComparison.OrdinalIgnoreCase) &&
        card.TranslationLanguage.Equals(target, StringComparison.OrdinalIgnoreCase) &&
        (Normalize(card.OriginalText) == Normalize(text) || Normalize(card.DisplayText) == Normalize(text));

    /// <summary>Picks the card with a translation and the most learning details.</summary>
    internal static Card MostComplete(IEnumerable<Card> cards) => cards.OrderByDescending(card =>
        !string.IsNullOrWhiteSpace(card.Translation)).ThenByDescending(card => card.HasLearningDetails).First();
}
