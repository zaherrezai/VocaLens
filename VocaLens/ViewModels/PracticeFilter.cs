using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>
/// The filters of the practice page and the cards they select.
/// The page only copies the control values in here and shows the result.
/// </summary>
internal sealed class PracticeFilter(ICardLibrary library, Guid? addToFolderId)
{
    /// <summary>Selected folders; each includes its subfolders. Empty means all cards.</summary>
    internal HashSet<Guid> Folders { get; } = [];
    /// <summary>Labels a card must have (any of them), for example "verb".</summary>
    internal HashSet<string> IncludedLabels { get; } = [];
    /// <summary>Labels a card must not have.</summary>
    internal HashSet<string> ExcludedLabels { get; } = [];
    internal DateTime From { get; set; } = DateTime.MinValue;
    internal DateTime Through { get; set; } = DateTime.MaxValue;
    /// <summary>Day of the week the card was created, or null for any day.</summary>
    internal DayOfWeek? Weekday { get; set; }
    /// <summary>Difficulty 1–5, or null for any difficulty.</summary>
    internal int? Difficulty { get; set; }
    internal bool OnlyUrgent { get; set; }
    internal bool OnlyFavorites { get; set; }

    /// <summary>True when the filters choose cards to add to a folder instead of practicing.</summary>
    internal bool IsAddingToFolder => addToFolderId != null;

    /// <summary>All cards, newest first.</summary>
    internal IReadOnlyList<Card> AllCards { get; } = library.Cards.OrderByDescending(card => card.CreatedAt).ToList();

    /// <summary>Cards in the selected folders, before the other filters.</summary>
    internal IReadOnlyList<Card> CardsInFolders()
    {
        if (Folders.Count == 0) return AllCards;
        var scope = Folders.SelectMany(id => library.CardsIn(id, includeSubfolders: true)).ToHashSet();
        return AllCards.Where(scope.Contains).ToList();
    }

    /// <summary>Cards that pass every filter, one per word and language. Cards already in the target folder are left out.</summary>
    internal List<Card> MatchingCards()
    {
        var alreadyInFolder = (addToFolderId is { } target ? library.CardsIn(target) : Array.Empty<Card>())
            .Select(CardIdentity.WordAndLanguageKey).ToHashSet();
        return CardsInFolders().Where(card =>
        {
            var date = card.CreatedAt.Date;
            var labels = card.Tags.Append(card.CardType.ToString()).Append(card.PartOfSpeech ?? "")
                .Select(NormalizeLabel).ToHashSet();
            return !alreadyInFolder.Contains(CardIdentity.WordAndLanguageKey(card)) &&
                (Difficulty == null || card.ReviewDifficulty == Difficulty) &&
                (!OnlyUrgent || card.IsUrgent) && (!OnlyFavorites || card.IsFavorite) &&
                date >= From && date <= Through && (Weekday == null || date.DayOfWeek == Weekday) &&
                (IncludedLabels.Count == 0 || IncludedLabels.Any(labels.Contains)) && !ExcludedLabels.Any(labels.Contains);
        }).GroupBy(CardIdentity.WordAndLanguageKey).Select(CardIdentity.MostComplete).ToList();
    }

    /// <summary>Number of different words in the selected folders.</summary>
    internal int UniqueCardsInFolders() => CardsInFolders().Select(CardIdentity.WordAndLanguageKey).Distinct().Count();

    /// <summary>Cycles a label between "any", "must have" and "must not have".</summary>
    internal void CycleLabel(string label)
    {
        string key = NormalizeLabel(label);
        if (IncludedLabels.Remove(key)) ExcludedLabels.Add(key);
        else if (!ExcludedLabels.Remove(key)) IncludedLabels.Add(key);
    }

    /// <summary>Maps German and plural label spellings to one form, for example "Verben" to "verb".</summary>
    internal static string NormalizeLabel(string term) => term.Trim().ToLowerInvariant() switch
    {
        "v" or "verben" or "verbs" => "verb",
        "adjektiv" or "adj" or "adjectives" => "adjective",
        "nomen" or "substantiv" or "nouns" => "noun",
        "phrases" => "phrase",
        "words" => "word",
        var value => value
    };
}
