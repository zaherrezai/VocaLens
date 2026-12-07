using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class PracticeView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly List<CardDraft> source;
    private List<CardDraft> cards = [];
    private readonly string? destination;
    private bool ready;
    private bool syncingCount;
    private readonly HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> include = [];
    private readonly HashSet<string> exclude = [];

    internal PracticeView(ScannerViewModel model, string? initialFolder, string? destination = null) // Sets up a practice session
    {
        this.model = model;
        this.destination = destination;
        source = model.Library.OrderByDescending(card => card.CreatedAt).ToList();
        InitializeComponent();
        PageHeader.Attach(this, model);
        LimitPanel.IsVisible = destination == null;
        if (destination != null) Title = $"Add to {destination}";
        var names = model.FolderNames.Concat(source.SelectMany(FoldersOf)).Distinct(StringComparer.OrdinalIgnoreCase).Order();
        foreach (var name in names)
        {
            var check = new CheckBox { IsChecked = StringComparer.OrdinalIgnoreCase.Equals(initialFolder, name) };
            check.SetDynamicResource(CheckBox.ColorProperty, "ThemeAccent");
            SemanticProperties.SetDescription(check, name);
            if (check.IsChecked) folders.Add(name);
            check.CheckedChanged += (_, e) =>
            {
                if (e.Value) folders.Add(name); else folders.Remove(name);
                Refresh();
            };
            int count = source.Count(card => FoldersOf(card).Contains(name, StringComparer.OrdinalIgnoreCase));
            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 10, Padding = new Thickness(OperatingSystem.IsWindows() ? 12 : 8, 0, OperatingSystem.IsWindows() ? 18 : 14, 0),
                MinimumHeightRequest = 44
            };
            row.Add(check);
            row.Add(new Label { Text = name, FontSize = 14.5, VerticalOptions = LayoutOptions.Center }, 1);
            var countLabel = new Label { Text = count.ToString(System.Globalization.CultureInfo.CurrentCulture), FontSize = 13, VerticalOptions = LayoutOptions.Center };
            countLabel.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
            row.Add(countLabel, 2);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => check.IsChecked = !check.IsChecked;
            row.GestureRecognizers.Add(tap);
            if (FolderChoices.Count > 0)
            {
                var divider = new BoxView { HeightRequest = 1 };
                divider.SetDynamicResource(BoxView.ColorProperty, "ThemeBorder");
                FolderChoices.Add(divider);
            }
            FolderChoices.Add(row);
        }
        Period.ItemsSource = new[] { "All dates", "Today", "Past 7 days", "Past month", "Custom dates" }.Select(UiLanguage.Get).ToArray();
        Weekday.ItemsSource = new[] { UiLanguage.Get("Every weekday") }.Concat(System.Globalization.CultureInfo.GetCultureInfo(UiLanguage.Current).DateTimeFormat.DayNames).ToArray();
        var labels = new[] { "Word", "Phrase", "Noun", "Verb", "Adjective" }
            .Concat(source.SelectMany(card => card.Tags.Concat(card.Categories).Append(card.PartOfSpeech ?? "")))
            .Where(term => !string.IsNullOrWhiteSpace(term)).DistinctBy(Normalize);
        foreach (var label in labels)
        {
            var button = new Button { Text = UiLanguage.Get(label), CommandParameter = label, Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = 16, MinimumHeightRequest = 34, Padding = new Thickness(14, 4), FontSize = 13.5, BorderWidth = 1 };
            PaintTerm(button, null);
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

    internal static IEnumerable<string> FoldersOf(CardDraft card) // Includes older unfiled cards
    {
        return card.ScanFolders.Concat(card.Categories).DefaultIfEmpty("Earlier cards");
    }

    private static string Normalize(string term) // Matches common grammar labels
    {
        return term.Trim().ToLowerInvariant() switch
        {
            "v" or "verben" or "verbs" => "verb",
            "adjektiv" or "adj" or "adjectives" => "adjective",
            "nomen" or "substantiv" or "nouns" => "noun",
            "phrases" => "phrase",
            "words" => "word",
            var value => value
        };
    }

    private void ToggleTerm(object? sender, EventArgs e) // Cycles a filter choice
    {
        if (sender is not Button { CommandParameter: string label } button) return;
        var key = Normalize(label);
        if (include.Remove(key)) exclude.Add(key);
        else if (!exclude.Remove(key)) include.Add(key);
        button.Text = include.Contains(key) ? $"+ {UiLanguage.Get(label)}" : exclude.Contains(key) ? $"− {UiLanguage.Get(label)}" : UiLanguage.Get(label);
        PaintTerm(button, include.Contains(key) ? true : exclude.Contains(key) ? false : null);
        Refresh();
    }

    // Neutral chip, included (accent tint) or excluded (red tint); theme colors so it fits light and dark palettes.
    private static void PaintTerm(Button button, bool? included)
    {
        button.RemoveDynamicResource(BackgroundColorProperty);
        button.RemoveDynamicResource(Button.BorderColorProperty);
        switch (included)
        {
            case true:
                button.SetDynamicResource(BackgroundColorProperty, "ThemeSoft");
                button.SetDynamicResource(Button.BorderColorProperty, "ThemeAccent");
                break;
            case false:
                button.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#FCE8E6"), Color.FromArgb("#3A2024"));
                button.SetAppThemeColor(Button.BorderColorProperty, Color.FromArgb("#C62828"), Color.FromArgb("#FFB4AB"));
                break;
            default:
                button.SetDynamicResource(BackgroundColorProperty, "ThemeRaised");
                button.SetDynamicResource(Button.BorderColorProperty, "ThemeLine");
                break;
        }
    }

    private void Reset(object? sender, EventArgs e) // Clears practice filters
    {
        foreach (var row in FolderChoices.Children.OfType<Grid>())
            foreach (var check in row.Children.OfType<CheckBox>()) check.IsChecked = false;
        include.Clear();
        exclude.Clear();
        foreach (var button in Types.Children.OfType<Button>())
        {
            button.Text = UiLanguage.Get((string)button.CommandParameter);
            PaintTerm(button, null);
        }
        Period.SelectedIndex = Weekday.SelectedIndex = Level.SelectedIndex = 0;
        Favorites.IsChecked = Urgent.IsChecked = false;
        Refresh();
    }

    private void Refresh() // Applies all practice filters
    {
        if (!ready) return;
        Dates.IsVisible = Period.SelectedIndex == 4;
        var end = Dates.IsVisible ? Through.Date ?? DateTime.Today : DateTime.MaxValue;
        var today = DateTime.Today;
        var start = Period.SelectedIndex switch { 1 => today, 2 => today.AddDays(-6), 3 => today.AddMonths(-1), 4 => From.Date ?? today, _ => DateTime.MinValue };
        var inFolders = source.Where(card => folders.Count == 0 || FoldersOf(card).Any(folders.Contains)).ToList();
        var inDestination = destination == null ? [] : source.Where(card => FoldersOf(card).Contains(destination,
            StringComparer.OrdinalIgnoreCase)).Select(CardIdentity.Variant).ToHashSet();
        cards = inFolders.Where(card =>
        {
            var date = card.CreatedAt.Date;
            var labels = card.Categories.Concat(card.Tags).Append(card.CardType.ToString()).Append(card.PartOfSpeech ?? "").Select(Normalize).ToHashSet();
            return !inDestination.Contains(CardIdentity.Variant(card)) &&
                (Level.SelectedIndex <= 0 || card.ReviewDifficulty == Level.SelectedIndex) &&
                (!Urgent.IsChecked || card.IsUrgent) && date >= start && date <= end && (Weekday.SelectedIndex <= 0 || (int)date.DayOfWeek == Weekday.SelectedIndex - 1)
                && (!Favorites.IsChecked || card.IsFavorite) && (include.Count == 0 || include.Any(labels.Contains)) && !exclude.Any(labels.Contains);
        }).GroupBy(CardIdentity.Variant).Select(CardIdentity.Best).ToList();
        int matching = cards.Count;
        bool validCount = destination != null || ReadCount(CountInput.Text) != null;
        CountHint.IsVisible = !validCount;
        if (destination == null) cards = cards.Take((int)Count.Value).ToList();
        Reason.Text = source.Count == 0 ? UiLanguage.Get("This folder has no cards yet.") :
            cards.Count == 0 ? UiLanguage.Get("No cards match these filters. Reset to practice this folder.") : string.Format(UiLanguage.Get("{0} unique cards in scope · {1} match"), inFolders.Select(CardIdentity.Variant).Distinct().Count(), matching);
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

    private async void Begin(object? sender, EventArgs e) // Starts the selected session
    {
        if (!Start.IsEnabled) return;
        if (destination == null) await Navigation.PushAsync(new CardsView(model, cards, practice: true));
        else await Navigation.PushAsync(new FolderSelectionView(model, destination, cards, this));
    }
}
