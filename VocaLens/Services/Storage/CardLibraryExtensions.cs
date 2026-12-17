using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>Small card edits that are saved right away.</summary>
internal static class CardLibraryExtensions
{
    /// <summary>Sets the difficulty (1–5, 0 clears it) and saves. On a failed save the old value is restored.</summary>
    internal static bool TrySaveDifficulty(this ICardLibrary library, Card card, int rating)
    {
        int? previousRating = card.DifficultyRating;
        int? previousDifficulty = card.Difficulty;
        card.DifficultyRating = rating == 0 ? null : rating;
        card.Difficulty = null;
        if (library.TrySave()) return true;
        card.DifficultyRating = previousRating;
        card.Difficulty = previousDifficulty;
        return false;
    }
}
