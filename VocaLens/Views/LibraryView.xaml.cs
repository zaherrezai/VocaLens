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
    private bool deleteUnlocked; // Only used in All Cards; locked again whenever the folder is opened
    private bool IsAllCards => folder == ScannerViewModel.AllCardsFolder;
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
        internal void RefreshDifficulty() => PropertyChanged?.Invoke(this, new(nameof(DifficultyIndex)));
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
        public Color RowColor => (Application.Current?.Resources[Selected ? "ThemeSoft" : "ThemeSurface"] as Color)
            ?? Colors.Transparent;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    internal LibraryView(ScannerViewModel model, string? folder = null, Func<CardDraft, bool>? matches = null) // Opens the library or a folder
    {
        this.model = model;
        this.folder = folder;
        this.matches = matches ?? (_ => true);
        InitializeComponent();
        if (folder != null) Title = IsAllCards ? UiLanguage.Get("All cards") : folder;
        PageHeader.Attach(this, model, showBack: folder != null);
        sortOptions = new[] { "Newest first", "Oldest first", "A–Z", "Z–A", "Urgent first" }.Select(UiLanguage.Get).ToArray();
    }

    internal bool IsLibraryRoot => folder == null;

    protected override void OnAppearing() // Reloads the folder contents
    {
        base.OnAppearing();
        deleteUnlocked = false;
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
        NewCard.IsVisible = SelectCards.IsVisible = DeleteCards.IsVisible = CopyCards.IsVisible =
            PasteCards.IsVisible = CutCards.IsVisible = SortCards.IsVisible = folder != null;
        // All Cards shows every card without owning any: nothing is added, moved or pasted into it.
        if (IsAllCards) NewCard.IsVisible = PasteCards.IsVisible = CutCards.IsVisible = false;
        UnlockDelete.IsVisible = IsAllCards;
        transferTitle = UiLanguage.Get(folder == null ? "Import folder" : "Export folder");
        TransferFolder.UpdateCaption(transferTitle);
        PasteCards.UpdateCaption(UiLanguage.Get("Paste here"));
        rows = visible.GroupBy(CardIdentity.Word).Select(group => new CardRow(group.ToArray())).ToArray();
        Heading.Text = $"{UiLanguage.Get(folder == null ? "Cards in library" : "Cards")} · {rows.Length}";
        List.IsVisible = folder != null;
        FolderPane.IsVisible = SelectFolders.IsVisible = DeleteFolders.IsVisible = NewFolder.IsVisible = folder == null;
        List.ItemsSource = folder == null ? null : rows;
        UpdateCardActions();
        Folders.Clear();
        folderButtons.Clear();
        if (folder != null) return;
        AddAllCardsFolder();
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
        if (ScannerViewModel.IsReservedFolderName(name) ||
            model.Library.Any(card => card.Categories.Contains(name, StringComparer.OrdinalIgnoreCase)) || !model.AddFolder(name))
            await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("This folder already exists."), "OK");
        Reload();
    }

    private void AddFolder(string name, Func<CardDraft, bool> filter) // Opens a folder from its row
    {
        int count = visible.Where(filter).Select(CardIdentity.Word).Distinct().Count();
        var button = new Button
        {
            Text = name, Padding = new Thickness(11, 0), FontSize = 14, CornerRadius = 6, BorderWidth = 0,
            MinimumHeightRequest = 44, ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 9)
        };
        button.SetDynamicResource(Button.ImageSourceProperty, "V9Icon_folder");
        button.SetDynamicResource(Button.TextColorProperty, "ThemeText");
        SemanticProperties.SetDescription(button, $"{name} ({count})");
        button.HandlerChanged += (_, _) =>
        {
#if WINDOWS
            if (button.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Button native)
                native.HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
#elif ANDROID
            if (button.Handler?.PlatformView is global::Android.Widget.Button native)
                native.Gravity = global::Android.Views.GravityFlags.Start | global::Android.Views.GravityFlags.CenterVertical;
#endif
        };
        folderButtons[name] = button;
        ApplyFolderSelectionColor(name, button);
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
        var remove = new ImageButton { IsVisible = !isEarlier, Style = ToolbarStyle };
        remove.SetDynamicResource(ImageButton.SourceProperty, "V9Icon_delete");
        SemanticProperties.SetDescription(remove, UiLanguage.Get("Delete folder") + " " + name);
        remove.Clicked += async (_, _) =>
        {
            var cards = model.Library.Where(filter).ToArray();
            if (!await DisplayAlertAsync(name, $"{UiLanguage.Get("Delete folder and all of its cards?")} ({cards.Select(CardIdentity.Word).Distinct().Count()})", UiLanguage.Get("Delete folder"), UiLanguage.Get("Cancel"))) return;
            foreach (var card in cards) model.Library.Remove(card);
            model.ForgetFolders(new[] { name });
            Reload();
        };
        var rename = new ImageButton { IsVisible = !isEarlier, Style = ToolbarStyle };
        rename.SetDynamicResource(ImageButton.SourceProperty, "V9Icon_edit");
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
            new ColumnDefinition(GridLength.Auto), new ColumnDefinition(44), new ColumnDefinition(44) } };
        row.Add(button);
        var total = new Label { Text = count.ToString(), VerticalOptions = LayoutOptions.Center, FontSize = 13,
            Margin = new Thickness(0, 0, 7, 0) };
        total.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        row.Add(total, 1);
        row.Add(rename, 2);
        row.Add(remove, 3);
        var surface = new Border { Content = row, StrokeThickness = 1, Padding = new Thickness(3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 } };
        Folders.Add(surface);
        ApplyFolderSelectionColor(name, button);
    }

    // The protected "All cards" row: opens every card, shows a lock, and has no rename, delete or selection.
    private void AddAllCardsFolder()
    {
        string title = UiLanguage.Get("All cards");
        int count = visible.Select(CardIdentity.Word).Distinct().Count();
        var button = new Button
        {
            Text = title, Padding = new Thickness(11, 0), FontSize = 14, CornerRadius = 6, BorderWidth = 0,
            FontAttributes = FontAttributes.Bold, BackgroundColor = Colors.Transparent,
            MinimumHeightRequest = 44, ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 9)
        };
        button.SetDynamicResource(Button.ImageSourceProperty, "V9Icon_cards");
        button.SetDynamicResource(Button.TextColorProperty, "ThemeText");
        SemanticProperties.SetDescription(button, $"{title} ({count})");
        SemanticProperties.SetHint(button, UiLanguage.Get("Protected folder with every card"));
        button.HandlerChanged += (_, _) =>
        {
#if WINDOWS
            if (button.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Button native)
                native.HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
#elif ANDROID
            if (button.Handler?.PlatformView is global::Android.Widget.Button native)
                native.Gravity = global::Android.Views.GravityFlags.Start | global::Android.Views.GravityFlags.CenterVertical;
#endif
        };
        button.Clicked += async (_, _) =>
        {
            if (!selectingFolders) await Navigation.PushAsync(new LibraryView(model, ScannerViewModel.AllCardsFolder, _ => true));
        };
        var total = new Label { Text = count.ToString(), VerticalOptions = LayoutOptions.Center, FontSize = 13,
            Margin = new Thickness(0, 0, 7, 0) };
        total.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        var locked = new Image { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center };
        locked.SetDynamicResource(Image.SourceProperty, "V9Icon_lock");
        SemanticProperties.SetDescription(locked, UiLanguage.Get("Protected folder with every card"));
        ToolTipProperties.SetText(locked, UiLanguage.Get("Protected folder with every card"));
        var row = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Auto), new ColumnDefinition(44), new ColumnDefinition(44) } };
        row.Add(button);
        row.Add(total, 1);
        row.Add(locked, 3);
        var surface = new Border { Content = row, StrokeThickness = 1, Padding = new Thickness(3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 } };
        surface.SetDynamicResource(BackgroundColorProperty, "ThemeSurface");
        surface.SetDynamicResource(Border.StrokeProperty, "ThemeLine");
        Folders.Add(surface);
    }

    // Deleting from All Cards removes a card everywhere, so it stays locked until the user unlocks it on purpose.
    private async void ToggleDeleteLock(object? sender, EventArgs e)
    {
        if (!IsAllCards) return;
        if (!deleteUnlocked && !await DisplayAlertAsync(UiLanguage.Get("All cards"),
                UiLanguage.Get("Cards deleted here are removed from every folder and cannot be restored. Unlock deleting?"),
                UiLanguage.Get("Unlock"), UiLanguage.Get("Cancel"))) return;
        deleteUnlocked = !deleteUnlocked;
        UpdateCardActions();
    }

    private static Style ToolbarStyle => (Style)Application.Current!.Resources["ToolbarIconButton"];

    // A selected folder must be obvious at a glance: the whole row gets the accent border and a tinted
    // background, and its folder icon turns into a check mark.
    private void ApplyFolderSelectionColor(string name, Button button)
    {
        bool selected = selectingFolders && selectedFolders.Contains(name);
        button.RemoveDynamicResource(BackgroundColorProperty);
        button.BackgroundColor = Colors.Transparent;
        button.SetDynamicResource(Button.ImageSourceProperty, selected ? "V9Icon_select" : "V9Icon_folder");
        if (button.Parent?.Parent is not Border surface) return;
        surface.SetDynamicResource(BackgroundColorProperty, selected ? "ThemeSoft" : "ThemeSurface");
        if (selected && Application.Current?.Resources["ThemeAccent"] is Color accent)
        {
            surface.RemoveDynamicResource(Border.StrokeProperty);
            surface.Stroke = new SolidColorBrush(accent); // The theme has no accent brush, only a color
        }
        else surface.SetDynamicResource(Border.StrokeProperty, "ThemeLine");
        surface.StrokeThickness = selected ? 2 : 1;
        surface.Padding = new Thickness(selected ? 2 : 3); // Same row height either way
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
        SelectFolders.UpdateIcon(!selectingFolders ? "select" :
            count == folderButtons.Count && count > 0 ? "unselect_active" : "selectall_active");
        SelectFolders.UpdateCaption(UiLanguage.Get(action));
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
                    await JsonSerializer.SerializeAsync(stream, new FolderFile(1, IsAllCards ? "VocaLens" : folder, visible));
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
            if (ScannerViewModel.IsReservedFolderName(name)) name += " (2)"; // System folder names stay reserved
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

    private async void ChangeDifficulty(object? sender, int rating)
    {
        if (sender is not DifficultyBar { BindingContext: CardRow row } || !rows.Contains(row)) return;
        if (model.TrySaveDifficulty(row.Primary, rating))
            row.RefreshDifficulty();
        else
            await DisplayAlertAsync(UiLanguage.Get("Difficulty"), UiLanguage.Get("Could not save cards on this device."), "OK");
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
        SelectCards.UpdateIcon(!selectingCards ? "select" :
            count == rows.Length && count > 0 ? "unselect_active" : "selectall_active");
        SelectCards.UpdateCaption(UiLanguage.Get(selectAction));
        DeleteCards.IsEnabled = CutCards.IsEnabled = CopyCards.IsEnabled = count > 0;
        if (IsAllCards)
        {
            DeleteCards.IsEnabled = count > 0 && deleteUnlocked;
            UnlockDelete.UpdateIcon(deleteUnlocked ? "unlock" : "lock");
            UnlockDelete.UpdateCaption(UiLanguage.Get(deleteUnlocked ? "Lock deleting" : "Unlock deleting"));
        }
        PasteCards.IsEnabled = clipboard is { Cards.Length: > 0 } saved &&
            !(saved.Cut && saved.SourceFolder.Equals(folder, StringComparison.OrdinalIgnoreCase));
    }

    private async void DeleteSelectedCards(object? sender, EventArgs e)
    {
        var cards = SelectedCards();
        int count = rows.Count(row => row.Selected);
        if (IsAllCards && !deleteUnlocked) return;
        if (cards.Length == 0 || !await DisplayAlertAsync(UiLanguage.Get("Delete cards"),
            $"{UiLanguage.Get("Delete selected cards permanently?")} ({count})", UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
        foreach (var card in cards) model.Library.Remove(card);
        model.SaveLibrary();
        selectingCards = false;
        deleteUnlocked = false; // One confirmed delete per unlock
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
        await Navigation.PushAsync(new CardsView(model, deck, start, IsAllCards ? null : folder));
    }

    private async void Practice(object? sender, EventArgs e) // Configures practice for this folder
    {
        await Navigation.PushAsync(new PracticeView(model, folder));
    }
}
