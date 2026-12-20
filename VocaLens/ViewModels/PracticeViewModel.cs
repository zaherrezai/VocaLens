using System.Globalization;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>
/// One folder in the practice folder list, indented by its depth in the tree.
/// Subfolders are folded until the user opens their parent, so long trees stay short.
/// </summary>
internal sealed class FolderChoice(Guid id, string name, int cardCount, int depth, FolderChoice? parent,
    bool isSelected, Action changed) : BaseViewModel
{
    private bool isSelected = isSelected;
    private bool isExpanded;

    /// <summary>The folder id.</summary>
    internal Guid Id { get; } = id;

    /// <summary>The folder that contains this one, or null for a top folder.</summary>
    internal FolderChoice? Parent { get; } = parent;

    /// <summary>Folder name with the number of cards, for example "Lektion 01 (12)".</summary>
    public string Text { get; } = $"{name} ({cardCount})";

    /// <summary>Left indent: subfolders are moved to the right.</summary>
    public Thickness Indent { get; } = new(depth * 18, 0, 0, 0);

    /// <summary>True when the folder has subfolders (then it shows an open/close arrow).</summary>
    public bool HasChildren { get; internal set; }

    /// <summary>True when the subfolders are shown.</summary>
    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (isExpanded == value) return;
            isExpanded = value;
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(ExpandText));
        }
    }

    /// <summary>Arrow of the open/close button.</summary>
    public string ExpandText => HasChildren ? (IsExpanded ? "▾" : "▸") : "";

    /// <summary>True when every parent folder is open, so this row is visible.</summary>
    public bool IsShown => Parent == null || Parent.IsExpanded && Parent.IsShown;

    /// <summary>True when the folder is part of the practice.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (isSelected == value) return;
            isSelected = value;
            OnPropertyChanged(nameof(IsSelected));
            changed();
        }
    }

    /// <summary>Tells the row that it may have been shown or hidden.</summary>
    internal void RefreshShown() => OnPropertyChanged(nameof(IsShown));
}

/// <summary>One word type or tag button. A tap cycles: any, must have (+), must not have (−).</summary>
internal sealed class LabelChoice(string label, PracticeFilter filter, Action changed) : BaseViewModel
{
    /// <summary>The label as stored on cards, for example "Verb" or a tag.</summary>
    internal string Label { get; } = label;

    private string Key => PracticeFilter.NormalizeLabel(Label);
    private bool IsIncluded => filter.IncludedLabels.Contains(Key);
    private bool IsExcluded => filter.ExcludedLabels.Contains(Key);

    /// <summary>Button text with + or − in front when the label is required or excluded.</summary>
    public string Text => IsIncluded ? $"+ {UiLanguage.Get(Label)}" : IsExcluded ? $"− {UiLanguage.Get(Label)}" : UiLanguage.Get(Label);

    /// <summary>Button color for the current state, taken from the app theme.</summary>
    public Color Background => ThemeColor(IsIncluded ? "ThemePrimary" : IsExcluded ? "ThemeSoft" : "ThemeRaised");

    /// <summary>Text color that fits <see cref="Background"/>.</summary>
    public Color Foreground => IsIncluded ? ThemeColor("ThemeOnPrimary") : ThemeColor(IsExcluded ? "ThemeOnSoft" : "ThemeText");

    private static Color ThemeColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color ? color : Colors.Gray;

    /// <summary>Moves to the next state (any, +, −) and updates the button.</summary>
    internal void Cycle()
    {
        filter.CycleLabel(Label);
        Refresh();
        changed();
    }

    /// <summary>Tells the button that its text and color may have changed.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Background));
        OnPropertyChanged(nameof(Foreground));
    }
}

/// <summary>
/// State of the practice setup page: folders, filters and the number of cards.
/// In "add words" mode the same filters choose cards to add to a folder.
/// The filtering itself is done by <see cref="PracticeFilter"/>.
/// </summary>
internal sealed class PracticeViewModel : BaseViewModel
{
    private const int MaxCardLimit = 500;
    private readonly ICardLibrary library;
    private readonly PracticeFilter filter;
    private readonly Guid? addToFolderId;
    private int periodIndex, weekdayIndex, difficultyIndex;
    private DateTime? fromDate = DateTime.Today.AddMonths(-1), throughDate = DateTime.Today;
    private bool onlyUrgent, onlyFavorites;
    private string limitText = "20";
    private double cardLimit = 20;
    private bool refreshing = true;

    /// <summary>Prepares the lists. <paramref name="initialFolder"/> is checked at the start.</summary>
    internal PracticeViewModel(ICardLibrary library, Guid? initialFolder, Guid? addToFolderId)
    {
        this.library = library;
        this.addToFolderId = addToFolderId;
        filter = new PracticeFilter(library, addToFolderId);
        var folders = new List<FolderChoice>();
        var byId = new Dictionary<Guid, FolderChoice>();
        foreach (var (folder, depth) in library.Descendants(CardFolder.RootId))
        {
            var parent = folder.ParentId is { } parentId ? byId.GetValueOrDefault(parentId) : null;
            var choice = new FolderChoice(folder.Id, folder.Name, library.CardsIn(folder.Id, includeSubfolders: true).Count,
                depth, parent, folder.Id == initialFolder, FolderSelectionChanged);
            if (parent != null) parent.HasChildren = true;
            byId[folder.Id] = choice;
            folders.Add(choice);
        }
        Folders = folders;
        // Open the parents of the starting folder so it can be seen.
        for (var open = Folders.FirstOrDefault(folder => folder.IsSelected)?.Parent; open != null; open = open.Parent)
            open.IsExpanded = true;
        foreach (var folder in Folders.Where(folder => folder.IsSelected)) filter.Folders.Add(folder.Id);
        // Folder paths saved as tags (for example "Lektion 4 › B – …") are left out: folders are chosen in the folder list.
        Labels = new[] { "Word", "Phrase", "Noun", "Verb", "Adjective" }
            .Concat(filter.AllCards.SelectMany(card => card.Tags.Append(card.PartOfSpeech ?? "")))
            .Where(term => !string.IsNullOrWhiteSpace(term) && !IsFolderPath(term)).DistinctBy(PracticeFilter.NormalizeLabel)
            .Select(label => new LabelChoice(label, filter, Refresh)).ToList();
        refreshing = false;
        Refresh();
    }

    /// <summary>Folder tree with check boxes.</summary>
    public IReadOnlyList<FolderChoice> Folders { get; }

    /// <summary>Word type and tag buttons.</summary>
    public IReadOnlyList<LabelChoice> Labels { get; }

    /// <summary>Page title in "add words" mode, otherwise null (the default title is used).</summary>
    internal string? AddToFolderTitle => addToFolderId is { } id ? $"Add to {library.FindFolder(id)?.Name}" : null;

    /// <summary>The number-of-cards box is shown only for practice, not when adding words.</summary>
    public bool ShowCardLimit => addToFolderId == null;

    /// <summary>Choices for the date-added picker.</summary>
    public string[] PeriodNames { get; } =
        new[] { "All dates", "Today", "Past 7 days", "Past month", "Custom dates" }.Select(UiLanguage.Get).ToArray();

    /// <summary>Choices for the weekday picker: "Every weekday" and the day names.</summary>
    public string[] WeekdayNames { get; } = new[] { UiLanguage.Get("Every weekday") }
        .Concat(CultureInfo.GetCultureInfo(UiLanguage.Current).DateTimeFormat.DayNames).ToArray();

    /// <summary>Choices for the difficulty picker.</summary>
    public string[] DifficultyNames { get; } = new[] { UiLanguage.Get("All difficulties") }.Concat(UiLanguage.DifficultyChoices()).ToArray();

    /// <summary>0 = all dates, 1 = today, 2 = past 7 days, 3 = past month, 4 = custom dates.</summary>
    public int PeriodIndex { get => periodIndex; set => SetFilter(ref periodIndex, value, nameof(PeriodIndex)); }

    /// <summary>0 = every weekday, then Sunday, Monday, …</summary>
    public int WeekdayIndex { get => weekdayIndex; set => SetFilter(ref weekdayIndex, value, nameof(WeekdayIndex)); }

    /// <summary>0 = all difficulties, then 1 (very easy) to 5 (very hard).</summary>
    public int DifficultyIndex { get => difficultyIndex; set => SetFilter(ref difficultyIndex, value, nameof(DifficultyIndex)); }

    /// <summary>First day of the custom date range.</summary>
    public DateTime? FromDate { get => fromDate; set => SetFilter(ref fromDate, value, nameof(FromDate)); }

    /// <summary>Last day of the custom date range.</summary>
    public DateTime? ThroughDate { get => throughDate; set => SetFilter(ref throughDate, value, nameof(ThroughDate)); }

    /// <summary>True when the custom date pickers are shown.</summary>
    public bool ShowDates => PeriodIndex == 4;

    /// <summary>Only cards marked as urgent.</summary>
    public bool OnlyUrgent { get => onlyUrgent; set => SetFilter(ref onlyUrgent, value, nameof(OnlyUrgent)); }

    /// <summary>Only favorite cards.</summary>
    public bool OnlyFavorites { get => onlyFavorites; set => SetFilter(ref onlyFavorites, value, nameof(OnlyFavorites)); }

    /// <summary>The typed number of cards. A valid number also moves the stepper.</summary>
    public string LimitText
    {
        get => limitText;
        set
        {
            if (limitText == (value ?? "")) return;
            limitText = value ?? "";
            if (ReadLimit(limitText) is { } limit) cardLimit = limit;
            OnPropertyChanged(nameof(LimitText));
            OnPropertyChanged(nameof(CardLimit));
            Refresh();
        }
    }

    /// <summary>The stepper value. Changing it also changes the typed number.</summary>
    public double CardLimit
    {
        get => cardLimit;
        set
        {
            if (cardLimit == value) return;
            cardLimit = value;
            limitText = ((int)value).ToString(CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(CardLimit));
            OnPropertyChanged(nameof(LimitText));
            Refresh();
        }
    }

    /// <summary>True when the typed number is not between 1 and 500.</summary>
    public bool ShowLimitHint => ShowCardLimit && ReadLimit(LimitText) == null;

    /// <summary>The cards that would be practiced or added now.</summary>
    internal List<Card> SelectedCards { get; private set; } = [];

    /// <summary>Line under the filters: how many cards are in scope and how many match.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>Text of the start button with the number of cards.</summary>
    public string StartText { get; private set; } = "";

    /// <summary>True when the start button can be pressed.</summary>
    public bool CanStart { get; private set; }

    /// <summary>The folder cards are added to in "add words" mode, otherwise null.</summary>
    internal Guid? AddToFolderId => addToFolderId;

    /// <summary>Opens or closes the subfolders of a folder row.</summary>
    internal void ToggleExpanded(FolderChoice folder)
    {
        if (!folder.HasChildren) return;
        folder.IsExpanded = !folder.IsExpanded;
        foreach (var row in Folders) row.RefreshShown();
    }

    // Tags like "Lektion 4 › B – Charaktereigenschaften" or "C1/Verben" are folder paths, not word types.
    private static bool IsFolderPath(string tag) => tag.Contains('›') || tag.Contains('/') || tag.Contains('>');

    /// <summary>Changes a label button to its next state.</summary>
    internal void CycleLabel(LabelChoice label) => label.Cycle();

    /// <summary>Clears all filters and folder choices.</summary>
    internal void Reset()
    {
        refreshing = true;
        foreach (var folder in Folders) folder.IsSelected = false;
        filter.Folders.Clear();
        filter.IncludedLabels.Clear();
        filter.ExcludedLabels.Clear();
        foreach (var label in Labels) label.Refresh();
        PeriodIndex = WeekdayIndex = DifficultyIndex = 0;
        OnlyUrgent = OnlyFavorites = false;
        refreshing = false;
        Refresh();
    }

    /// <summary>Reads a number from 1 to 500, or returns null.</summary>
    internal static int? ReadLimit(string? text)
    {
        int value = 0;
        foreach (char digit in text?.Trim() ?? "")
        {
            if (!char.IsDigit(digit)) return null;
            value = value * 10 + (int)char.GetNumericValue(digit);
            if (value > MaxCardLimit) return null;
        }
        return value > 0 ? value : null;
    }

    private void FolderSelectionChanged()
    {
        filter.Folders.Clear();
        foreach (var folder in Folders.Where(folder => folder.IsSelected)) filter.Folders.Add(folder.Id);
        Refresh();
    }

    private void SetFilter<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
        Refresh();
    }

    // Copies the choices into the filter and updates the summary and the start button.
    private void Refresh()
    {
        if (refreshing) return;
        var today = DateTime.Today;
        filter.Through = ShowDates ? ThroughDate ?? today : DateTime.MaxValue;
        filter.From = PeriodIndex switch
        {
            1 => today, 2 => today.AddDays(-6), 3 => today.AddMonths(-1), 4 => FromDate ?? today, _ => DateTime.MinValue
        };
        filter.Weekday = WeekdayIndex <= 0 ? null : (DayOfWeek)(WeekdayIndex - 1);
        filter.Difficulty = DifficultyIndex <= 0 ? null : DifficultyIndex;
        filter.OnlyUrgent = OnlyUrgent;
        filter.OnlyFavorites = OnlyFavorites;

        var cards = filter.MatchingCards();
        int matching = cards.Count;
        bool validLimit = !ShowCardLimit || ReadLimit(LimitText) != null;
        if (ShowCardLimit) cards = cards.Take((int)CardLimit).ToList();
        SelectedCards = cards;
        Summary = filter.AllCards.Count == 0 ? UiLanguage.Get("This folder has no cards yet.") :
            cards.Count == 0 ? UiLanguage.Get("No cards match these filters. Reset to practice this folder.") :
            string.Format(UiLanguage.Get("{0} unique cards in scope · {1} match"), filter.UniqueCardsInFolders(), matching);
        CanStart = validLimit && cards.Count > 0;
        StartText = ShowCardLimit ? $"{UiLanguage.Get("Start practice")} ({cards.Count})" : $"{UiLanguage.Get("Choose words")} ({cards.Count})";
        foreach (string name in new[] { nameof(ShowDates), nameof(ShowLimitHint), nameof(Summary), nameof(CanStart), nameof(StartText) })
            OnPropertyChanged(name);
    }
}
