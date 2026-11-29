using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class LibraryView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly string? folder;
    private readonly Func<CardDraft, bool> matches;
    private List<CardDraft> visible = [];

    internal LibraryView(ScannerViewModel model, string? folder = null, Func<CardDraft, bool>? matches = null) // Opens the library or a folder
    {
        this.model = model;
        this.folder = folder;
        this.matches = matches ?? (_ => true);
        InitializeComponent();
    }

    protected override void OnAppearing() // Reloads the folder contents
    {
        base.OnAppearing();
        Reload();
    }

    private void Reload() // Refreshes card organization
    {
        visible = model.Library.Where(matches).OrderByDescending(card => card.CreatedAt).ToList();
        Heading.Text = $"{folder ?? "Cards"} ({visible.Count})";
        List.ItemsSource = visible;
        Folders.Clear();
        if (folder != null) return;
        AddFolder("Words", card => card.CardType == CardType.Word);
        AddFolder("Phrases", card => card.CardType == CardType.Phrase);
        var names = visible.SelectMany(card => card.Categories).Distinct(StringComparer.OrdinalIgnoreCase).Order();
        foreach (var name in names) AddFolder(name, card => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase));
    }

    private void AddFolder(string name, Func<CardDraft, bool> filter) // Adds a folder shortcut
    {
        var button = new Button { Text = $"{name}  ({visible.Count(filter)})   ›", HorizontalOptions = LayoutOptions.Fill };
        button.Clicked += async (_, _) => await Navigation.PushAsync(new LibraryView(model, name, filter));
        Folders.Add(button);
    }

    private async void OpenCard(object? sender, SelectionChangedEventArgs e) // Opens one saved card
    {
        if (e.CurrentSelection.FirstOrDefault() is not CardDraft card) return;
        List.SelectedItem = null;
        await Navigation.PushAsync(new CardsView(model, new[] { card }));
    }

    private async void Practice(object? sender, EventArgs e) // Configures practice for this folder
    {
        await Navigation.PushAsync(new PracticeView(model, visible));
    }

    private async void EditCard(object? sender, EventArgs e) // Organizes a saved card
    {
        if (sender is not Button { BindingContext: CardDraft card }) return;
        var urgent = card.IsUrgent ? "Clear urgent" : "Mark urgent";
        var choice = await DisplayActionSheetAsync(card.DisplayText, "Cancel", null, "Folders", "Difficulty", urgent);
        if (choice == urgent) card.IsUrgent = !card.IsUrgent;
        else if (choice == "Folders")
        {
            var names = await DisplayPromptAsync("Folders", "Separate folder names with commas.", initialValue: string.Join(", ", card.Categories));
            if (names == null) return;
            card.Categories = names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        else if (choice == "Difficulty")
        {
            string[] levels = ["Easy", "Medium", "Hard"];
            var level = await DisplayActionSheetAsync("Difficulty", "Cancel", null, levels);
            int selected = Array.IndexOf(levels, level);
            if (selected < 0) return;
            card.Difficulty = selected + 1;
        }
        else return;
        model.SaveLibrary();
        Reload();
    }


}
