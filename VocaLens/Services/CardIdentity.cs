using System.Text.RegularExpressions;
using VocaLens.ViewModels;

namespace VocaLens.Services;

internal static class CardIdentity
{
    internal static string Normalize(string text) => Regex.Replace(text.Trim().Normalize(), @"\s+", " ").ToUpperInvariant();

    internal static (CardType Kind, string Source, string Text) Word(CardDraft card) =>
        (card.CardType, card.SourceLanguage.ToLowerInvariant(), Normalize(card.DisplayText));

    internal static ((CardType Kind, string Source, string Text) Word, string Target) Variant(CardDraft card) =>
        (Word(card), card.TranslationLanguage.ToLowerInvariant());

    internal static bool Matches(CardDraft card, CardType kind, string source, string target, string text) =>
        card.CardType == kind && card.SourceLanguage.Equals(source, StringComparison.OrdinalIgnoreCase) &&
        card.TranslationLanguage.Equals(target, StringComparison.OrdinalIgnoreCase) &&
        (Normalize(card.OriginalText) == Normalize(text) || Normalize(card.DisplayText) == Normalize(text));

    internal static CardDraft Best(IEnumerable<CardDraft> cards) => cards.OrderByDescending(card =>
        !string.IsNullOrWhiteSpace(card.Translation)).ThenByDescending(card => card.HasLearningDetails).First();
}
