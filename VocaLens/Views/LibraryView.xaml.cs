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
        List.IsVisible = folder != null;
        FolderPane.IsVisible = NewFolder.IsVisible = folder == null;
        List.ItemsSource = folder == null ? null : visible;
        Folders.Clear();
        if (folder != null) return;
        var names = model.FolderNames.Concat(visible.SelectMany(card => card.ScanFolders.Concat(card.Categories)))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);
        foreach (var name in names)
            AddFolder(name, card => card.ScanFolders.Concat(card.Categories).Contains(name, StringComparer.OrdinalIgnoreCase));
        if (visible.Any(card => card.ScanFolders.Count == 0 && card.Categories.Count == 0))
            AddFolder("Earlier cards", card => card.ScanFolders.Count == 0 && card.Categories.Count == 0);
        if (Folders.Count == 0) Folders.Add(new Label { Text = "Scan an image or create your first folder." });
    }

    private async void CreateFolder(object? sender, EventArgs e) // Creates a personal folder
    {
        var name = (await DisplayPromptAsync("New folder", "Folder name", maxLength: 80))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase) ||
            model.Library.Any(card => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase)) || !model.AddFolder(name))
            await DisplayAlertAsync("Folders", "This folder already exists.", "OK");
        Reload();
    }

    private void AddFolder(string name, Func<CardDraft, bool> filter) // Opens a folder from its row
    {
        var button = new Button { Text = $"{name}   ({visible.Count(filter)})   ›", CornerRadius = 14,
            BorderColor = Color.FromArgb("#CBBCE7"), BorderWidth = 1, Padding = new Thickness(14,8) };
        button.SetAppThemeColor(Button.BackgroundColorProperty, Colors.White, Color.FromArgb("#30283C"));
        button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#483372"), Colors.White);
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
            var names = model.FolderNames.Concat(model.Library.SelectMany(entry => entry.Categories))
                .Except(model.Library.SelectMany(entry => entry.ScanFolders), StringComparer.OrdinalIgnoreCase)
                .Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
            if (names.Length == 0)
            {
                await DisplayAlertAsync("Folders", "Create a personal folder from the library first.", "OK");
                return;
            }
            var labels = names.Select(name => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase) ? $"✓ {name}" : name).ToArray();
            var selected = await DisplayActionSheetAsync("Choose a folder to add or remove", "Cancel", null, labels);
            int position = Array.IndexOf(labels, selected);
            if (position < 0) return;
            string name = names[position];
            if (card.Categories.RemoveAll(item => item.Equals(name, StringComparison.OrdinalIgnoreCase)) == 0)
                card.Categories.Add(name);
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
