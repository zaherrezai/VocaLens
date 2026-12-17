using VocaLens.Models;
using VocaLens.Services;
using VocaLens.ViewModels;
using VocaLens.Services.Storage;

namespace VocaLens.Views;

/// <summary>
/// Practice setup: choose folders and filters, then start practice.
/// When opened from a folder's "Add words", the same filters pick cards to add to that folder.
/// </summary>
public partial class PracticeView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly ICardLibrary library;
    private readonly PracticeFilter filter;
    private readonly Guid? destination;
    private List<Card> cards = [];
    private bool ready;
    private bool widePractice;

    private void ResizePractice(object? sender, EventArgs e)
    {
        if (PracticeRatings == null || PracticeSecondary == null) return;
        bool wide = OperatingSystem.IsWindows() && PracticeLayout.Width >= 805;
        if (wide == widePractice) return;
        widePractice = wide;
        if (wide) PracticeLayout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var oldPanel = wide ? PracticePrimary : PracticeSecondary;
        var newPanel = wide ? PracticeSecondary : PracticePrimary;
        foreach (var panel in new[] { PracticeTypes, PracticeRatings })
        {
            oldPanel.Remove(panel);
            newPanel.Add(panel);
        }
        PracticeSecondary.IsVisible = wide;
        if (!wide) PracticeLayout.ColumnDefinitions.RemoveAt(1);
    }
    private bool syncingCount;

    internal PracticeView(IPageFactory pages, ICardLibrary library, Guid? initialFolder, Guid? destination = null)
    {
        this.pages = pages;
        this.library = library;
        this.destination = destination;
        filter = new PracticeFilter(library, destination);
        InitializeComponent();
        PageHeader.Attach(this, pages);
        LimitPanel.IsVisible = destination == null;
        if (destination is { } target) Title = $"Add to {library.FindFolder(target)?.Name}";
        // Folders are listed as a tree; choosing a folder includes its subfolders.
        foreach (var (folder, depth) in library.Descendants(CardFolder.RootId))
        {
            Guid id = folder.Id;
            var check = new CheckBox { IsChecked = id == initialFolder };
            SemanticProperties.SetDescription(check, library.PathOf(id));
            if (check.IsChecked) filter.Folders.Add(id);
            check.CheckedChanged += (_, e) =>
            {
                if (e.Value) filter.Folders.Add(id); else filter.Folders.Remove(id);
                Refresh();
            };
            int count = library.CardsIn(id, includeSubfolders: true).Count;
            var row = new Grid { Margin = new Thickness(depth * 18, 0, 0, 0),
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            row.Add(check);
            row.Add(new Label { Text = $"{folder.Name} ({count})", VerticalOptions = LayoutOptions.Center }, 1);
            FolderChoices.Add(row);
        }
        Period.ItemsSource = new[] { "All dates", "Today", "Past 7 days", "Past month", "Custom dates" }.Select(UiLanguage.Get).ToArray();
        Weekday.ItemsSource = new[] { UiLanguage.Get("Every weekday") }.Concat(System.Globalization.CultureInfo.GetCultureInfo(UiLanguage.Current).DateTimeFormat.DayNames).ToArray();
        var labels = new[] { "Word", "Phrase", "Noun", "Verb", "Adjective" }
            .Concat(filter.AllCards.SelectMany(card => card.Tags.Append(card.PartOfSpeech ?? "")))
            .Where(term => !string.IsNullOrWhiteSpace(term)).DistinctBy(PracticeFilter.NormalizeLabel);
        foreach (var label in labels)
        {
            var button = new Button { Text = UiLanguage.Get(label), CommandParameter = label, Margin = new Thickness(0,0,6,4) };
            button.Clicked += ToggleTerm;
            Types.Children.Add(button);
        }
        Level.ItemsSource = new[] { UiLanguage.Get("All difficulties") }.Concat(UiLanguage.DifficultyChoices()).ToArray();
        Period.SelectedIndex = Weekday.SelectedIndex = Level.SelectedIndex = 0;
        From.Date = DateTime.Today.AddMonths(-1);
        Through.Date = DateTime.Today;
        ready = true;
        Refresh();
    }

    /// <summary>Cycles a label button between any, must have (+) and must not have (−).</summary>
    private void ToggleTerm(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string label } button) return;
        filter.CycleLabel(label);
        var key = PracticeFilter.NormalizeLabel(label);
        var include = filter.IncludedLabels;
        var exclude = filter.ExcludedLabels;
        button.Text = include.Contains(key) ? $"+ {UiLanguage.Get(label)}" : exclude.Contains(key) ? $"− {UiLanguage.Get(label)}" : UiLanguage.Get(label);
        button.BackgroundColor = Color.FromArgb(include.Contains(key) ? "#DCCEFF" : exclude.Contains(key) ? "#F7D5DE" : "#EEE8FA");
        Refresh();
    }

    /// <summary>Clears practice filters.</summary>
    private void Reset(object? sender, EventArgs e)
    {
        foreach (var row in FolderChoices.Children.OfType<Grid>())
            foreach (var check in row.Children.OfType<CheckBox>()) check.IsChecked = false;
        filter.IncludedLabels.Clear();
        filter.ExcludedLabels.Clear();
        foreach (var button in Types.Children.OfType<Button>())
        {
            button.Text = UiLanguage.Get((string)button.CommandParameter);
            button.BackgroundColor = Color.FromArgb("#EEE8FA");
        }
        Period.SelectedIndex = Weekday.SelectedIndex = Level.SelectedIndex = 0;
        Favorites.IsChecked = Urgent.IsChecked = false;
        Refresh();
    }

    /// <summary>Copies the control values into the filter and shows how many cards match.</summary>
    private void Refresh()
    {
        if (!ready) return;
        Dates.IsVisible = Period.SelectedIndex == 4;
        var today = DateTime.Today;
        filter.Through = Dates.IsVisible ? Through.Date ?? today : DateTime.MaxValue;
        filter.From = Period.SelectedIndex switch
        {
            1 => today, 2 => today.AddDays(-6), 3 => today.AddMonths(-1), 4 => From.Date ?? today, _ => DateTime.MinValue
        };
        filter.Weekday = Weekday.SelectedIndex <= 0 ? null : (DayOfWeek)(Weekday.SelectedIndex - 1);
        filter.Difficulty = Level.SelectedIndex <= 0 ? null : Level.SelectedIndex;
        filter.OnlyUrgent = Urgent.IsChecked;
        filter.OnlyFavorites = Favorites.IsChecked;

        cards = filter.MatchingCards();
        int matching = cards.Count;
        bool validCount = destination != null || ReadCount(CountInput.Text) != null;
        CountHint.IsVisible = !validCount;
        if (destination == null) cards = cards.Take((int)Count.Value).ToList();
        Reason.Text = filter.AllCards.Count == 0 ? UiLanguage.Get("This folder has no cards yet.") :
            cards.Count == 0 ? UiLanguage.Get("No cards match these filters. Reset to practice this folder.") :
            string.Format(UiLanguage.Get("{0} unique cards in scope · {1} match"), filter.UniqueCardsInFolders(), matching);
        Reason.IsVisible = true;
        Start.IsEnabled = validCount && cards.Count > 0;
        Start.Text = destination == null ? $"{UiLanguage.Get("Start practice")} ({cards.Count})" : $"{UiLanguage.Get("Choose words")} ({cards.Count})";
    }

    private static int? ReadCount(string? text)
    {
        int value = 0;
        foreach (char digit in text?.Trim() ?? "")
        {
            if (!char.IsDigit(digit)) return null;
            value = value * 10 + (int)char.GetNumericValue(digit);
            if (value > 500) return null;
        }
        return value > 0 ? value : null;
    }

    private void TypedCount(object? sender, TextChangedEventArgs e)
    {
        if (!ready || syncingCount) return;
        syncingCount = true;
        if (ReadCount(e.NewTextValue) is { } count) Count.Value = count;
        syncingCount = false;
        Refresh();
    }

    private void StepCount(object? sender, ValueChangedEventArgs e)
    {
        if (!ready || syncingCount) return;
        syncingCount = true;
        CountInput.Text = ((int)e.NewValue).ToString(System.Globalization.CultureInfo.InvariantCulture);
        syncingCount = false;
        Refresh();
    }

    private void FilterChanged(object? sender, EventArgs e) => Refresh(); // Updates matching count

    /// <summary>Starts the selected session.</summary>
    private async void Begin(object? sender, EventArgs e)
    {
        if (!Start.IsEnabled) return;
        if (destination is { } folder) await Navigation.PushAsync(pages.CreateAddToFolderPage(folder, cards, this));
        else await Navigation.PushAsync(pages.CreatePracticeCardPage(cards));
    }
}
