using System.Collections.ObjectModel;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>
/// State and actions for one folder of the card library: its subfolders and cards,
/// selection, sorting and clipboard. Dialogs and navigation stay in the view.
/// </summary>
internal sealed class LibraryViewModel : BaseViewModel
{
    /// <summary>Selection mode of the library page.</summary>
    internal enum SelectionState { Off, Some, All }

    /// <summary>Copied or cut items. Shared by all library pages so items can be pasted into another folder.</summary>
    private sealed record Clipboard(Guid SourceFolderId, Guid[] FolderIds, Card[] Cards, bool Cut);
    private static Clipboard? clipboard;

    internal static readonly string[] SortOptions = ["Newest first", "Oldest first", "A–Z", "Z–A", "Urgent first"];

    private readonly ICardLibrary library;
    private bool isSelecting;
    private int sortIndex;

    internal LibraryViewModel(ICardLibrary library, Guid folderId)
    {
        this.library = library;
        FolderId = folderId;
    }

    internal Guid FolderId { get; }
    internal bool Exists => library.FindFolder(FolderId) != null;
    internal bool IsRoot => FolderId == CardFolder.RootId;
    public string Title => IsRoot ? UiLanguage.Get("Cards") : library.FindFolder(FolderId)?.Name ?? "";
    /// <summary>Breadcrumb shown above the list, e.g. "German / Work".</summary>
    public string Location => IsRoot ? "" : library.PathOf(FolderId);
    public string Heading { get; private set; } = "";
    public ObservableCollection<LibraryItem> Items { get; } = [];
    internal IReadOnlyList<CardItem> CardRows => Items.OfType<CardItem>().ToList();

    internal int SortIndex
    {
        get => sortIndex;
        set
        {
            if (sortIndex == value || value < 0 || value >= SortOptions.Length) return;
            sortIndex = value;
            Reload();
        }
    }

    public bool IsSelecting
    {
        get => isSelecting;
        private set
        {
            if (isSelecting == value) return;
            isSelecting = value;
            OnPropertyChanged(nameof(IsSelecting));
        }
    }

    internal SelectionState Selection => !IsSelecting ? SelectionState.Off
        : Items.Count > 0 && Items.All(item => item.Selected) ? SelectionState.All : SelectionState.Some;
    internal int SelectedCount => Items.Count(item => item.Selected);
    internal FolderItem[] SelectedFolders => Items.OfType<FolderItem>().Where(item => item.Selected).ToArray();
    internal CardItem[] SelectedCardRows => Items.OfType<CardItem>().Where(item => item.Selected).ToArray();
    internal Card[] SelectedCards => SelectedCardRows.SelectMany(row => row.Members).Distinct().ToArray();
    internal bool CanRename => SelectedFolders.Length == 1 && SelectedCardRows.Length == 0;
    internal bool CanPaste => clipboard is { } saved && (saved.FolderIds.Length > 0 || saved.Cards.Length > 0) &&
        !(saved.Cut && saved.SourceFolderId == FolderId);

    /// <summary>Reads the subfolders and cards of this folder again, keeping the current selection.</summary>
    internal void Reload()
    {
        var selectedFolders = SelectedFolders.Select(item => item.Folder.Id).ToHashSet();
        var selectedCards = SelectedCards.Select(card => card.Id).ToHashSet();
        Items.Clear();

        foreach (var folder in library.ChildFolders(FolderId))
        {
            int subfolders = library.ChildFolders(folder.Id).Count;
            int cards = library.CardsIn(folder.Id, includeSubfolders: true).Select(CardIdentity.WordKey).Distinct().Count();
            Items.Add(new FolderItem(folder, subfolders, cards) { Selected = selectedFolders.Contains(folder.Id) });
        }

        var members = library.CardsIn(FolderId);
        var ordered = sortIndex switch
        {
            1 => members.OrderBy(card => card.CreatedAt),
            2 => members.OrderBy(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            3 => members.OrderByDescending(card => card.DisplayText, StringComparer.CurrentCultureIgnoreCase),
            4 => members.OrderByDescending(card => card.IsUrgent).ThenBy(card => card.DisplayText),
            _ => members.OrderByDescending(card => card.CreatedAt)
        };
        foreach (var group in ordered.GroupBy(CardIdentity.WordKey))
        {
            var row = new CardItem(group.ToArray());
            row.Selected = row.Members.Any(card => selectedCards.Contains(card.Id));
            Items.Add(row);
        }

        int folderCount = Items.Count(item => item is FolderItem);
        int cardCount = Items.Count - folderCount;
        Heading = $"{UiLanguage.Get("Folders")} · {folderCount}    {UiLanguage.Get("Cards")} · {cardCount}";
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Location));
    }

    /// <summary>Cycles: start selecting, select all, clear and stop.</summary>
    internal void CycleSelection()
    {
        if (!IsSelecting) IsSelecting = true;
        else if (Items.Any(item => !item.Selected))
            foreach (var item in Items) item.Selected = true;
        else
            ClearSelection();
    }

    /// <summary>Clears the selection and leaves selection mode.</summary>
    internal void ClearSelection()
    {
        foreach (var item in Items) item.Selected = false;
        IsSelecting = false;
    }

    /// <summary>Selects or unselects one row.</summary>
    internal void Toggle(LibraryItem item) => item.Selected = !item.Selected;

    /// <summary>Creates a subfolder here. Returns null when the name is taken or empty.</summary>
    internal CardFolder? CreateFolder(string name) => library.CreateFolder(FolderId, name);

    /// <summary>Renames the one selected folder. Returns false when the name is taken.</summary>
    internal bool RenameSelectedFolder(string name) =>
        CanRename && library.RenameFolder(SelectedFolders[0].Folder.Id, name);

    /// <summary>Deletes the selected folders (with their subfolders) and the selected cards.</summary>
    /// <returns>The number of cards that were removed from the library.</returns>
    internal int DeleteSelected()
    {
        var cards = SelectedCards;
        int removed = library.DeleteFolders(SelectedFolders.Select(item => item.Folder.Id));
        library.DeleteCards(cards);
        ClearSelection();
        return removed + cards.Length;
    }

    /// <summary>Puts the selected folders and cards on the clipboard for pasting elsewhere.</summary>
    internal void CopySelected() => StoreSelection(cut: false);

    /// <summary>Like copy, but pasting moves them out of this folder.</summary>
    internal void CutSelected() => StoreSelection(cut: true);

    private void StoreSelection(bool cut)
    {
        var folders = SelectedFolders.Select(item => item.Folder.Id).ToArray();
        var cards = SelectedCards;
        if (folders.Length == 0 && cards.Length == 0) return;
        clipboard = new Clipboard(FolderId, folders, cards, cut);
        ClearSelection();
    }

    /// <summary>Pastes the clipboard into this folder.</summary>
    /// <returns>False when a folder could not be pasted because this folder is inside it.</returns>
    internal bool Paste()
    {
        if (!CanPaste || clipboard is not { } saved) return true;
        bool allPasted = true;
        foreach (var folderId in saved.FolderIds.Where(id => library.FindFolder(id) != null))
        {
            bool done = saved.Cut ? library.MoveFolder(folderId, FolderId) : library.CopyFolder(folderId, FolderId) != null;
            allPasted &= done;
        }
        foreach (var card in saved.Cards.Where(library.Cards.Contains))
        {
            library.LinkCard(card, FolderId);
            if (saved.Cut && saved.SourceFolderId != FolderId) library.UnlinkCard(card, saved.SourceFolderId);
        }
        if (saved.Cut) clipboard = null;
        return allPasted;
    }

    /// <summary>Cards in this folder and its subfolders, for practice and export.</summary>
    internal IReadOnlyList<Card> AllCards() => library.CardsIn(FolderId, includeSubfolders: true);

    /// <summary>Card rows as decks of language variants, for the card viewer.</summary>
    internal Card[][] Deck(IEnumerable<CardItem> rows) => rows.Select(item => item.Members
        .GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase)
        .Select(CardIdentity.MostComplete).ToArray()).ToArray();

    /// <summary>Saves the library. Returns false when saving failed.</summary>
    internal bool Save() => library.TrySave();

    /// <summary>Writes this folder with its subfolders and cards to a JSON file in the cache and returns its path.</summary>
    internal async Task<string> ExportToFileAsync()
    {
        string directory = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "VocaLens-folder.json");
        await using (var stream = File.Create(path))
            await new FolderTransfer(library).ExportAsync(FolderId, stream);
        return path;
    }

    /// <summary>Imports a folder file as a new subfolder of this folder and returns the new folder. Call <see cref="Save"/> after it.</summary>
    /// <exception cref="InvalidDataException">The file is not a VocaLens folder file.</exception>
    internal Task<CardFolder> ImportFolderAsync(Stream input) => new FolderTransfer(library).ImportAsync(input, FolderId);

    /// <summary>Saves a new difficulty for a card row. Returns false when saving failed.</summary>
    internal bool SetDifficulty(CardItem row, int rating)
    {
        if (!Items.Contains(row) || !library.TrySaveDifficulty(row.Primary, rating)) return false;
        row.RefreshDifficulty();
        return true;
    }
}
