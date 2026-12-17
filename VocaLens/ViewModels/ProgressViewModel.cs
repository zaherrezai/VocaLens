using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>Numbers for the progress page: how many cards exist, were practiced, and reviews per day.</summary>
internal sealed class ProgressViewModel : BaseViewModel
{
    private readonly Dictionary<DateTime, int> reviewsPerDay;
    private int rangeIndex;
    private int[] dailyReviews = [];

    /// <summary>Reads the numbers from the card library.</summary>
    internal ProgressViewModel(ICardLibrary library)
    {
        var cards = library.Cards;
        CardCount = cards.Count;
        PracticedCount = cards.Count(card => card.ReviewCount > 0);
        PracticedTodayCount = cards.Count(card => card.LastReviewedAt?.LocalDateTime.Date == DateTime.Today);
        TotalReviews = cards.Sum(card => card.ReviewCount);
        reviewsPerDay = cards.Where(card => card.LastReviewedAt.HasValue)
            .GroupBy(card => card.LastReviewedAt!.Value.LocalDateTime.Date)
            .ToDictionary(group => group.Key, group => group.Count());
        UpdateDailyReviews();
    }

    /// <summary>All cards in the library.</summary>
    internal int CardCount { get; }

    /// <summary>Cards that were practiced at least once.</summary>
    internal int PracticedCount { get; }

    /// <summary>Cards that were last practiced today.</summary>
    internal int PracticedTodayCount { get; }

    /// <summary>All reviews of all cards together.</summary>
    internal int TotalReviews { get; }

    /// <summary>Names of the chart ranges for the picker.</summary>
    internal static string[] RangeNames => ["Past week", "Past month"];

    /// <summary>0 = past week, 1 = past month. Changing it updates <see cref="DailyReviews"/>.</summary>
    internal int RangeIndex
    {
        get => rangeIndex;
        set
        {
            if (rangeIndex == value) return;
            rangeIndex = value;
            UpdateDailyReviews();
        }
    }

    /// <summary>Number of days shown in the chart.</summary>
    internal int DayCount => RangeIndex == 1 ? 30 : 7;

    /// <summary>First day shown in the chart.</summary>
    internal DateTime FirstDay => DateTime.Today.AddDays(1 - DayCount);

    /// <summary>Last day shown in the chart (today).</summary>
    internal DateTime LastDay => DateTime.Today;

    /// <summary>For each day in the range, how many cards were last reviewed on that day. Oldest day first.</summary>
    internal int[] DailyReviews => dailyReviews;

    /// <summary>Share of <paramref name="value"/> in all cards, from 0 to 1.</summary>
    internal float ShareOfAllCards(int value) => CardCount == 0 ? 0 : (float)value / CardCount;

    private void UpdateDailyReviews()
    {
        dailyReviews = Enumerable.Range(1 - DayCount, DayCount)
            .Select(offset => reviewsPerDay.GetValueOrDefault(DateTime.Today.AddDays(offset))).ToArray();
        OnPropertyChanged(nameof(RangeIndex));
        OnPropertyChanged(nameof(DailyReviews));
    }
}
