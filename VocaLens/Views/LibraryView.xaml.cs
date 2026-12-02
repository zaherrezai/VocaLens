using VocaLens.Services;
using VocaLens.ViewModels;
using System.Text.Json;
using System.ComponentModel;

namespace VocaLens.Views;

public partial class LibraryView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly string? folder;
    private readonly Func<CardDraft, bool> matches;
    private List<CardDraft> visible = [];
    private CardRow[] rows = [];
    private bool selectingCards;
    private bool selectingFolders;
    private readonly HashSet<string> selectedFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> folderButtons = new(StringComparer.OrdinalIgnoreCase);
    private string transferTitle = "";
    private int sortIndex;
    private readonly string[] sortOptions;
    private static CardClipboard? clipboard;

    private sealed record CardClipboard(string SourceFolder, CardDraft[] Cards, bool Cut);

    internal sealed record FolderBatch(string Name, CardDraft[] Cards);

    private sealed class CardRow(CardDraft[] members) : INotifyPropertyChanged
    {
        internal CardDraft[] Members { get; } = members;
        internal CardDraft Primary => CardIdentity.Best(Members);
        public string DisplayText => Primary.DisplayText;
        public string LanguagePairs => $"{Primary.SourceLanguage.ToUpperInvariant()} → {string.Join(" / ",
            Members.Select(card => card.TranslationLanguage.ToUpperInvariant()).Distinct())}";
        public int DifficultyIndex => Primary.ReviewDifficulty ?? 0;
        public static string[] Ratings { get; } = Enumerable.Range(0, 6)
            .Select(rating => new string('●', rating) + new string('○', 5 - rating)).ToArray();
        public string[] DifficultyOptions => Ratings;
        private bool selected;
        internal bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                PropertyChanged?.Invoke(this, new(nameof(RowColor)));
            }
        }
        public Color RowColor => Selected ? Color.FromArgb("#DCCEFF") : Colors.Transparent;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    internal LibraryView(ScannerViewModel model, string? folder = null, Func<CardDraft, bool>? matches = null) // Opens the library or a folder
    {
        this.model = model;
        this.folder = folder;
        this.matches = matches ?? (_ => true);
        InitializeComponent();
        PageHeader.Attach(this, model);
        sortOptions = new[] { "Newest first", "Oldest first", "A–Z", "Z–A", "Urgent first" }.Select(UiLanguage.Get).ToArray();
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
        visible = (sortIndex switch
        {
            1 => members.OrderBy(card => card.CreatedAt),
            2 => members.OrderBy(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            3 => members.OrderByDescending(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            4 => members.OrderByDescending(card => card.IsUrgent).ThenBy(card => card.DisplayText),
            _ => members.OrderByDescending(card => card.CreatedAt)
        }).ToList();
        FolderActions.IsVisible = folder != null;
        transferTitle = UiLanguage.Get(folder == null ? "Import folder" : "Export folder");
        SemanticProperties.SetDescription(TransferFolder, transferTitle);
        ToolTipProperties.SetText(TransferFolder, transferTitle);
        rows = visible.GroupBy(CardIdentity.Word).Select(group => new CardRow(group.ToArray())).ToArray();
        Heading.Text = $"{folder ?? UiLanguage.Get("Cards")} ({rows.Length})";
        List.IsVisible = folder != null;
        FolderPane.IsVisible = SelectFolders.IsVisible = DeleteFolders.IsVisible = NewFolder.IsVisible = PracticeButton.IsVisible = folder == null;
        List.ItemsSource = folder == null ? null : rows;
        UpdateCardActions();
        Folders.Clear();
        folderButtons.Clear();
        if (folder != null) return;
        var names = model.FolderNames.Concat(visible.SelectMany(PracticeView.FoldersOf)).Prepend("Earlier cards")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => !name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase))
            .ThenBy(name => name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var name in names)
            AddFolder(name, card => PracticeView.FoldersOf(card).Contains(name, StringComparer.OrdinalIgnoreCase));
        if (Folders.Count == 0) Folders.Add(new Label { Text = UiLanguage.Get("Scan an image or create your first folder.") });
        selectedFolders.RemoveWhere(name => !folderButtons.ContainsKey(name));
        UpdateFolderActions();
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
        folderButtons[name] = button;
        ApplyFolderSelectionColor(name, button);
        button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#483372"), Colors.White);
        button.Clicked += async (_, _) =>
        {
            if (selectingFolders)
            {
                if (!selectedFolders.Add(name)) selectedFolders.Remove(name);
                ApplyFolderSelectionColor(name, button);
                UpdateFolderActions();
                return;
            }
            await Navigation.PushAsync(new LibraryView(model, name, filter));
        };
        bool isEarlier = name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase);
        var remove = new Button { Text = "×", WidthRequest = 44, HeightRequest = 44, Padding = 0, FontSize = 22,
            BackgroundColor = Colors.Transparent, IsVisible = !isEarlier };
        remove.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#77506C"), Colors.Lavender);
        SemanticProperties.SetDescription(remove, UiLanguage.Get("Delete folder") + " " + name);
        remove.Clicked += async (_, _) =>
        {
            var cards = model.Library.Where(filter).ToArray();
            if (!await DisplayAlertAsync(name, $"{UiLanguage.Get("Delete folder and all of its cards?")} ({cards.Select(CardIdentity.Word).Distinct().Count()})", UiLanguage.Get("Delete folder"), UiLanguage.Get("Cancel"))) return;
            foreach (var card in cards) model.Library.Remove(card);
            model.ForgetFolders(new[] { name });
            Reload();
        };
        var rename = new Button { Text = "✎", WidthRequest = 44, HeightRequest = 44, Padding = 0,
            FontSize = 20, BackgroundColor = Colors.Transparent,
            IsVisible = !isEarlier };
        rename.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#77506C"), Colors.Lavender);
        SemanticProperties.SetDescription(rename, UiLanguage.Get("Rename folder") + " " + name);
        rename.Clicked += async (_, _) =>
        {
            var replacement = (await DisplayPromptAsync(UiLanguage.Get("Rename folder"), UiLanguage.Get("Folder name"),
                initialValue: name, maxLength: 80))?.Trim();
            if (string.IsNullOrWhiteSpace(replacement) || replacement == name) return;
            if (!model.RenameFolder(name, replacement))
                await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("This folder already exists."), "OK");
            Reload();
        };
        var row = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(44), new ColumnDefinition(44) } };
        row.Add(button);
        row.Add(rename, 1);
        row.Add(remove, 2);
        Folders.Add(row);
    }

    private void ApplyFolderSelectionColor(string name, Button button)
    {
        if (selectedFolders.Contains(name))
            button.BackgroundColor = Color.FromArgb("#DCCEFF");
        else
            button.SetAppThemeColor(Button.BackgroundColorProperty, Colors.White, Color.FromArgb("#30283C"));
    }

    private void ToggleFolderSelection(object? sender, EventArgs e)
    {
        if (!selectingFolders)
        {
            selectingFolders = true;
        }
        else if (selectedFolders.Count < folderButtons.Count)
        {
            selectedFolders.UnionWith(folderButtons.Keys);
        }
        else
        {
            selectedFolders.Clear();
            selectingFolders = false;
        }
        foreach (var pair in folderButtons) ApplyFolderSelectionColor(pair.Key, pair.Value);
        UpdateFolderActions();
    }

    private void UpdateFolderActions()
    {
        if (folder != null) return;
        int count = selectedFolders.Count;
        string action = !selectingFolders ? "Select" : count == folderButtons.Count && count > 0 ? "Deselect all" : "Select all";
        SelectFolders.Source = !selectingFolders ? "action_select.png" :
            count == folderButtons.Count && count > 0 ? "action_deselect_all.png" : "action_select_all.png";
        string label = UiLanguage.Get(action);
        SemanticProperties.SetDescription(SelectFolders, label);
        ToolTipProperties.SetText(SelectFolders, label);
        DeleteFolders.IsEnabled = count > 0;
    }

    private async void DeleteSelectedFolders(object? sender, EventArgs e)
    {
        var batches = FolderBatches().Where(batch => selectedFolders.Contains(batch.Name)).ToArray();
        var cards = batches.SelectMany(batch => batch.Cards).Distinct().ToArray();
        if (batches.Length == 0 || !await DisplayAlertAsync(UiLanguage.Get("Delete folders"),
            $"{UiLanguage.Get("Delete selected folders and all of their cards?")} {batches.Length} / {cards.Select(CardIdentity.Word).Distinct().Count()}",
            UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
        foreach (var card in cards) model.Library.Remove(card);
        model.ForgetFolders(batches.Select(batch => batch.Name));
        selectedFolders.Clear();
        selectingFolders = false;
        Reload();
    }

    private FolderBatch[] FolderBatches()
    {
        var names = model.FolderNames.Concat(visible.SelectMany(PracticeView.FoldersOf)).Prepend("Earlier cards")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => !name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase))
            .ThenBy(name => name, StringComparer.CurrentCultureIgnoreCase);
        return names.Select(name => new FolderBatch(name, visible.Where(card =>
            PracticeView.FoldersOf(card).Contains(name, StringComparer.OrdinalIgnoreCase)).ToArray())).ToArray();
    }

    private async void ChooseSort(object? sender, EventArgs e)
    {
        string? selected = await DisplayActionSheetAsync(UiLanguage.Get("Order"), UiLanguage.Get("Cancel"), null, sortOptions);
        int index = Array.IndexOf(sortOptions, selected);
        if (index < 0 || index == sortIndex) return;
        sortIndex = index;
        Reload();
    }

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
                await Share.Default.RequestAsync(new ShareFileRequest(transferTitle,
                    new ShareFile(path, "application/json")));
                return;
            }

            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = transferTitle });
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
            await DisplayAlertAsync(transferTitle, name, "OK");
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            await DisplayAlertAsync(transferTitle, UiLanguage.Get("Could not transfer the folder."), "OK");
        }
        finally { TransferFolder.IsEnabled = true; }
    }

    private async void AddWords(object? sender, EventArgs e) // Filters words to add
    {
        await Navigation.PushAsync(new PracticeView(model, null, folder));
    }

    private void DifficultyChanged(object? sender, EventArgs e)
    {
        if (sender is not Picker { BindingContext: CardRow row } picker ||
            picker.SelectedIndex < 0 || picker.SelectedIndex == row.DifficultyIndex) return;
        row.Primary.DifficultyRating = picker.SelectedIndex == 0 ? null : picker.SelectedIndex;
        row.Primary.Difficulty = null;
        model.SaveLibrary();
    }

    private void StyleDifficultyPicker(object? sender, EventArgs e)
    {
        if (sender is not Picker picker) return;
#if ANDROID
        if (picker.Handler?.PlatformView is Android.Views.View androidPicker)
            androidPicker.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
#elif WINDOWS
        if (picker.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.ComboBox windowsPicker)
            windowsPicker.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
#endif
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

    private async void ChooseCards(object? sender, EventArgs e)
    {
        if (folder != null && visible.Count > 0)
            await Navigation.PushAsync(new CardBulkSelectionView(model, folder, visible));
    }

    private void ToggleCardSelection(object? sender, EventArgs e)
    {
        if (!selectingCards)
        {
            selectingCards = true;
        }
        else if (rows.Any(row => !row.Selected))
        {
            foreach (var row in rows) row.Selected = true;
        }
        else
        {
            foreach (var row in rows) row.Selected = false;
            selectingCards = false;
        }
        UpdateCardActions();
    }

    private CardDraft[] SelectedCards() => rows.Where(row => row.Selected).SelectMany(row => row.Members).Distinct().ToArray();

    private void UpdateCardActions()
    {
        if (folder == null) return;
        int count = rows.Count(row => row.Selected);
        string selectAction = !selectingCards ? "Select" : count == rows.Length && count > 0 ? "Deselect all" : "Select all";
        SelectCards.Source = !selectingCards ? "action_select.png" :
            count == rows.Length && count > 0 ? "action_deselect_all.png" : "action_select_all.png";
        string selectLabel = UiLanguage.Get(selectAction);
        SemanticProperties.SetDescription(SelectCards, selectLabel);
        ToolTipProperties.SetText(SelectCards, selectLabel);
        DeleteCards.IsEnabled = CutCards.IsEnabled = CopyCards.IsEnabled = count > 0;
        PasteCards.IsEnabled = clipboard is { Cards.Length: > 0 } saved &&
            !(saved.Cut && saved.SourceFolder.Equals(folder, StringComparison.OrdinalIgnoreCase));
    }

    private async void DeleteSelectedCards(object? sender, EventArgs e)
    {
        var cards = SelectedCards();
        int count = rows.Count(row => row.Selected);
        if (cards.Length == 0 || !await DisplayAlertAsync(UiLanguage.Get("Delete cards"),
            $"{UiLanguage.Get("Delete selected cards permanently?")} ({count})", UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
        foreach (var card in cards) model.Library.Remove(card);
        model.SaveLibrary();
        selectingCards = false;
        Reload();
    }

    private void CutSelectedCards(object? sender, EventArgs e) => StoreSelectedCards(true);

    private void CopySelectedCards(object? sender, EventArgs e) => StoreSelectedCards(false);

    private void StoreSelectedCards(bool cut)
    {
        if (folder == null) return;
        var cards = SelectedCards();
        if (cards.Length == 0) return;
        clipboard = new(folder, cards, cut);
        selectingCards = false;
        foreach (var row in rows) row.Selected = false;
        UpdateCardActions();
    }

    private void PasteCardsHere(object? sender, EventArgs e)
    {
        if (folder == null || clipboard is not { Cards.Length: > 0 } saved ||
            saved.SourceFolder.Equals(folder, StringComparison.OrdinalIgnoreCase)) return;
        foreach (var card in saved.Cards.Where(model.Library.Contains))
        {
            if (!PracticeView.FoldersOf(card).Contains(folder, StringComparer.OrdinalIgnoreCase)) card.Categories.Add(folder);
            if (saved.Cut) RemoveMembership(card, saved.SourceFolder);
        }
        if (saved.Cut) clipboard = null;
        model.SaveLibrary();
        Reload();
    }

    private async void OpenCard(object? sender, SelectionChangedEventArgs e) // Opens the folder at the selected row
    {
        if (e.CurrentSelection.FirstOrDefault() is not CardRow row || List.ItemsSource is not CardRow[] rows) return;
        if (selectingCards)
        {
            row.Selected = !row.Selected;
            List.SelectedItem = null;
            UpdateCardActions();
            return;
        }
        int start = Array.IndexOf(rows, row);
        if (start < 0) return;
        List.SelectedItem = null;
        var deck = rows.Select(item => item.Members
            .GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase)
            .Select(CardIdentity.Best).ToArray()).ToArray();
        await Navigation.PushAsync(new CardsView(model, deck, start, folder));
    }

    private async void Practice(object? sender, EventArgs e) // Configures practice for this folder
    {
        await Navigation.PushAsync(new PracticeView(model, folder));
    }

    private async void EditCard(object? sender, EventArgs e) // Organizes a saved card
    {
        if (sender is not Button { BindingContext: CardRow row }) return;
        var card = row.Primary;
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
        model.SaveLibrary();
        Reload();
    }


}
