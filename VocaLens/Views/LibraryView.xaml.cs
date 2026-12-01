using VocaLens.Services;
using VocaLens.ViewModels;
using System.Text.Json;

namespace VocaLens.Views;

public partial class LibraryView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly string? folder;
    private readonly Func<CardDraft, bool> matches;
    private List<CardDraft> visible = [];

    private sealed record CardRow(CardDraft[] Members)
    {
        internal CardDraft Primary => CardIdentity.Best(Members);
        public string DisplayText => Primary.DisplayText;
        public string LanguagePairs => $"{Primary.SourceLanguage.ToUpperInvariant()} → {string.Join(" / ",
            Members.Select(card => card.TranslationLanguage.ToUpperInvariant()).Distinct())}";
        public bool IsUrgent => Members.Any(card => card.IsUrgent);
    }

    internal LibraryView(ScannerViewModel model, string? folder = null, Func<CardDraft, bool>? matches = null) // Opens the library or a folder
    {
        this.model = model;
        this.folder = folder;
        this.matches = matches ?? (_ => true);
        InitializeComponent();
        PageHeader.Attach(this, model);
        Sort.ItemsSource = new[] { "Newest first", "Oldest first", "A–Z", "Z–A", "Urgent first" }.Select(UiLanguage.Get).ToArray();
        Sort.SelectedIndex = 0;
    }

    internal bool IsLibraryRoot => folder == null;

    protected override void OnAppearing() // Reloads the folder contents
    {
        base.OnAppearing();
        Reload();
    }

    private void Reload() // Refreshes card organization
    {
        var members = model.Library.Where(matches);
        visible = (Sort.SelectedIndex switch
        {
            1 => members.OrderBy(card => card.CreatedAt),
            2 => members.OrderBy(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            3 => members.OrderByDescending(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            4 => members.OrderByDescending(card => card.IsUrgent).ThenBy(card => card.DisplayText),
            _ => members.OrderByDescending(card => card.CreatedAt)
        }).ToList();
        FolderActions.IsVisible = folder != null;
        TransferFolder.Text = UiLanguage.Get(folder == null ? "Import folder" : "Export folder");
        var rows = visible.GroupBy(CardIdentity.Word).Select(group => new CardRow(group.ToArray())).ToArray();
        Heading.Text = $"{folder ?? UiLanguage.Get("Cards")} ({rows.Length})";
        List.IsVisible = folder != null;
        FolderPane.IsVisible = NewFolder.IsVisible = PracticeButton.IsVisible = folder == null;
        List.ItemsSource = folder == null ? null : rows;
        Folders.Clear();
        if (folder != null) return;
        var names = model.FolderNames.Concat(visible.SelectMany(PracticeView.FoldersOf))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);
        foreach (var name in names)
            AddFolder(name, card => PracticeView.FoldersOf(card).Contains(name, StringComparer.OrdinalIgnoreCase));
        if (Folders.Count == 0) Folders.Add(new Label { Text = UiLanguage.Get("Scan an image or create your first folder.") });
    }

    private async void CreateFolder(object? sender, EventArgs e) // Creates a personal folder
    {
        var name = (await DisplayPromptAsync(UiLanguage.Get("New folder"), UiLanguage.Get("Folder name"), maxLength: 80))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase) ||
            model.Library.Any(card => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase)) || !model.AddFolder(name))
            await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("This folder already exists."), "OK");
        Reload();
    }

    private void AddFolder(string name, Func<CardDraft, bool> filter) // Opens a folder from its row
    {
        var button = new Button { Text = $"{name}   ({visible.Where(filter).Select(CardIdentity.Word).Distinct().Count()})   ›", CornerRadius = 14,
            BorderColor = Color.FromArgb("#CBBCE7"), BorderWidth = 1, Padding = new Thickness(14,8) };
        button.SetAppThemeColor(Button.BackgroundColorProperty, Colors.White, Color.FromArgb("#30283C"));
        button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#483372"), Colors.White);
        button.Clicked += async (_, _) => await Navigation.PushAsync(new LibraryView(model, name, filter));
        var remove = new Button { Text = "×", WidthRequest = 44, HeightRequest = 44, Padding = 0, FontSize = 22, BackgroundColor = Colors.Transparent };
        remove.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#77506C"), Colors.Lavender);
        SemanticProperties.SetDescription(remove, UiLanguage.Get("Delete folder") + " " + name);
        remove.Clicked += async (_, _) =>
        {
            if (!await DisplayAlertAsync(name, UiLanguage.Get("Remove this folder? Its cards will stay in the library."), UiLanguage.Get("Delete folder"), UiLanguage.Get("Cancel"))) return;
            foreach (var card in model.Library.Where(filter)) RemoveMembership(card, name);
            model.ForgetFolder(name);
            Reload();
        };
        var row = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(button);
        row.Add(remove, 1);
        Folders.Add(row);
    }

    private void SortChanged(object? sender, EventArgs e) => Reload(); // Applies the folder order

    private sealed record FolderFile(int Version, string Name, List<CardDraft> Cards);

    private async void Transfer(object? sender, EventArgs e)
    {
        TransferFolder.IsEnabled = false;
        try
        {
            if (folder != null)
            {
                string directory = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "VocaLens-folder.json");
                await using (var stream = File.Create(path))
                    await JsonSerializer.SerializeAsync(stream, new FolderFile(1, folder, visible));
                await Share.Default.RequestAsync(new ShareFileRequest(TransferFolder.Text,
                    new ShareFile(path, "application/json")));
                return;
            }

            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = TransferFolder.Text });
            if (file == null) return;
            await using var input = await file.OpenReadAsync();
            var data = await JsonSerializer.DeserializeAsync<FolderFile>(input);
            if (data is not { Version: 1, Cards: not null } || string.IsNullOrWhiteSpace(data.Name) ||
                data.Name.Trim().Length > 80 || data.Cards.Any(card => card == null || card.Id == Guid.Empty ||
                    string.IsNullOrWhiteSpace(card.OriginalText) || card.WordIndexes == null ||
                    card.Examples == null || card.Synonyms == null || card.Antonyms == null ||
                    card.Tags == null || card.Prepositions == null))
                throw new InvalidDataException();

            string name = data.Name.Trim();
            if (name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase)) name = "Earlier cards (imported)";
            var merged = model.Library.GroupBy(card => card.Id).ToDictionary(group => group.Key, group => group.First());
            var added = new List<CardDraft>();
            foreach (var card in data.Cards)
            {
                if (!merged.TryGetValue(card.Id, out var existing))
                {
                    existing = merged.Values.FirstOrDefault(entry => CardIdentity.Matches(entry, card.CardType,
                        card.SourceLanguage, card.TranslationLanguage, card.OriginalText));
                    if (existing == null)
                    {
                        card.Categories = [];
                        card.ScanFolders = [];
                        added.Add(card);
                        existing = card;
                    }
                    merged.Add(card.Id, existing);
                }
                if (!PracticeView.FoldersOf(existing).Contains(name, StringComparer.OrdinalIgnoreCase))
                    existing.Categories.Add(name);
            }
            model.AddFolder(name);
            foreach (var card in added) model.Library.Add(card);
            model.SaveLibrary();
            Reload();
            await DisplayAlertAsync(TransferFolder.Text, name, "OK");
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            await DisplayAlertAsync(TransferFolder.Text, UiLanguage.Get("Could not transfer the folder."), "OK");
        }
        finally { TransferFolder.IsEnabled = true; }
    }

    private async void AddWords(object? sender, EventArgs e) // Filters words to add
    {
        await Navigation.PushAsync(new PracticeView(model, null, folder));
    }

    private void Urgent(object? sender, EventArgs e) // Marks a word for review
    {
        if (sender is not Button { BindingContext: CardRow row }) return;
        bool urgent = !row.IsUrgent;
        foreach (var card in row.Members) card.IsUrgent = urgent;
        model.SaveLibrary();
        Reload();
    }

    private void Remove(object? sender, EventArgs e) // Removes this membership
    {
        if (folder == null || sender is not Button { BindingContext: CardRow row }) return;
        foreach (var card in row.Members) RemoveMembership(card, folder);
        model.SaveLibrary();
        Reload();
    }

    internal static void RemoveMembership(CardDraft card, string folder) // Removes only the current folder link
    {
        card.Categories.RemoveAll(name => name.Equals(folder, StringComparison.OrdinalIgnoreCase));
        card.ScanFolders.RemoveAll(name => name.Equals(folder, StringComparison.OrdinalIgnoreCase));
        if (folder == "Earlier cards" && card.Categories.Count + card.ScanFolders.Count == 0)
            card.Categories.Add("Unfiled");
    }

    private async void ChooseRemoval(object? sender, EventArgs e) // Selects folder members to remove
    {
        if (folder != null && visible.Count > 0)
            await Navigation.PushAsync(new FolderSelectionView(model, folder, visible, null));
    }

    private async void OpenCard(object? sender, SelectionChangedEventArgs e) // Opens one saved card
    {
        if (e.CurrentSelection.FirstOrDefault() is not CardRow row) return;
        List.SelectedItem = null;
        var variants = row.Members.GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase)
            .Select(CardIdentity.Best);
        await Navigation.PushAsync(new CardsView(model, variants));
    }

    private async void Practice(object? sender, EventArgs e) // Configures practice for this folder
    {
        await Navigation.PushAsync(new PracticeView(model, folder));
    }

    private async void EditCard(object? sender, EventArgs e) // Organizes a saved card
    {
        if (sender is not Button { BindingContext: CardRow row }) return;
        var card = row.Primary;
        var urgent = card.IsUrgent ? UiLanguage.Get("Clear urgent") : UiLanguage.Get("Mark urgent");
        var choice = await DisplayActionSheetAsync(card.DisplayText, UiLanguage.Get("Cancel"), null, UiLanguage.Get("Folders"), UiLanguage.Get("Difficulty"), urgent);
        if (choice == urgent) card.IsUrgent = !card.IsUrgent;
        else if (choice == UiLanguage.Get("Folders"))
        {
            var names = model.FolderNames.Concat(model.Library.SelectMany(entry => entry.Categories))
                .Except(model.Library.SelectMany(entry => entry.ScanFolders), StringComparer.OrdinalIgnoreCase)
                .Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
            if (names.Length == 0)
            {
                await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("Create a personal folder from the library first."), "OK");
                return;
            }
            var labels = names.Select(name => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase) ? $"✓ {name}" : name).ToArray();
            var selected = await DisplayActionSheetAsync(UiLanguage.Get("Choose a folder to add or remove"), UiLanguage.Get("Cancel"), null, labels);
            int position = Array.IndexOf(labels, selected);
            if (position < 0) return;
            string name = names[position];
            if (card.Categories.RemoveAll(item => item.Equals(name, StringComparison.OrdinalIgnoreCase)) == 0)
                card.Categories.Add(name);
        }
        else if (choice == UiLanguage.Get("Difficulty"))
        {
            string[] levels = [UiLanguage.Get("Easy"), UiLanguage.Get("Medium"), UiLanguage.Get("Hard")];
            var level = await DisplayActionSheetAsync(UiLanguage.Get("Difficulty"), UiLanguage.Get("Cancel"), null, levels);
            int selected = Array.IndexOf(levels, level);
            if (selected < 0) return;
            card.Difficulty = selected + 1;
        }
        else return;
        model.SaveLibrary();
        Reload();
    }


}
