using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>
/// Shows one folder of the card library with its subfolders and cards.
/// The view only handles dialogs and navigation; the folder logic is in <see cref="LibraryViewModel"/>.
/// </summary>
public partial class LibraryView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly ICardLibrary cardLibrary;
    private readonly LibraryViewModel library;

    /// <summary>Opens the library root, or the folder with <paramref name="folderId"/>.</summary>
    internal LibraryView(IPageFactory pages, ICardLibrary cardLibrary, Guid? folderId = null)
    {
        this.pages = pages;
        this.cardLibrary = cardLibrary;
        library = new LibraryViewModel(cardLibrary, folderId ?? CardFolder.RootId);
        InitializeComponent();
        BindingContext = library;
        PageHeader.Attach(this, pages, showBack: !library.IsRoot);
    }

    /// <summary>True for the top level of the library; the side navigation uses it to avoid opening it twice.</summary>
    internal bool IsLibraryRoot => library.IsRoot;

    /// <inheritdoc/>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!library.Exists)
        {
            // The folder was deleted or moved away while this page was in the back stack.
            await Navigation.PopAsync();
            return;
        }
        Reload();
    }

    private void Reload()
    {
        library.Reload();
        Title = library.Title;
        NewCard.IsVisible = !library.IsRoot;
        UpdateToolbar();
    }

    private void UpdateToolbar()
    {
        var state = library.Selection;
        SelectItems.UpdateIcon(state switch
        {
            LibraryViewModel.SelectionState.Off => "select",
            LibraryViewModel.SelectionState.All => "unselect_active",
            _ => "selectall_active"
        });
        SelectItems.UpdateCaption(UiLanguage.Get(state switch
        {
            LibraryViewModel.SelectionState.Off => "Select",
            LibraryViewModel.SelectionState.All => "Deselect all",
            _ => "Select all"
        }));
        // Show only the buttons that make sense now, so the toolbar stays short
        // and Import/Export are not pushed out of view.
        bool selecting = library.IsSelecting;
        bool any = library.SelectedCount > 0;
        DeleteItems.IsVisible = CopyItems.IsVisible = CutItems.IsVisible = RenameFolder.IsVisible = selecting;
        DeleteItems.IsEnabled = CopyItems.IsEnabled = CutItems.IsEnabled = any;
        RenameFolder.IsEnabled = library.CanRename;
        PasteItems.IsVisible = library.CanPaste;
        PasteItems.IsEnabled = library.CanPaste;
        ImportFolder.IsVisible = !selecting;
        ExportFolder.IsVisible = !selecting && !library.IsRoot;
    }

    private async Task<bool> SaveAsync()
    {
        if (library.Save()) return true;
        await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("Could not save cards on this device."), "OK");
        return false;
    }

    private async void CreateFolder(object? sender, EventArgs e)
    {
        var name = (await DisplayPromptAsync(UiLanguage.Get("New folder"), UiLanguage.Get("Folder name"),
            maxLength: CardLibrary.MaxFolderNameLength))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (library.CreateFolder(name) == null)
            await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("This folder already exists."), "OK");
        else
            await SaveAsync();
        Reload();
    }

    private async void RenameSelectedFolder(object? sender, EventArgs e)
    {
        if (!library.CanRename) return;
        string current = library.SelectedFolders[0].Folder.Name;
        var name = (await DisplayPromptAsync(UiLanguage.Get("Rename folder"), UiLanguage.Get("Folder name"),
            initialValue: current, maxLength: CardLibrary.MaxFolderNameLength))?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name == current) return;
        if (!library.RenameSelectedFolder(name))
            await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("This folder already exists."), "OK");
        else
            await SaveAsync();
        Reload();
    }

    private void ToggleSelection(object? sender, EventArgs e)
    {
        library.CycleSelection();
        UpdateToolbar();
    }

    private async void DeleteSelected(object? sender, EventArgs e)
    {
        int folders = library.SelectedFolders.Length;
        int cards = library.SelectedCardRows.Length;
        if (folders + cards == 0) return;
        string question = folders > 0
            ? $"{UiLanguage.Get("Delete selected folders and all of their cards?")} {folders} / {cards}"
            : $"{UiLanguage.Get("Delete selected cards permanently?")} ({cards})";
        if (!await DisplayAlertAsync(UiLanguage.Get(folders > 0 ? "Delete folders" : "Delete cards"), question,
                UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
        library.DeleteSelected();
        await SaveAsync();
        Reload();
    }

    private void CopySelected(object? sender, EventArgs e)
    {
        library.CopySelected();
        UpdateToolbar();
    }

    private void CutSelected(object? sender, EventArgs e)
    {
        library.CutSelected();
        UpdateToolbar();
    }

    private async void PasteHere(object? sender, EventArgs e)
    {
        bool allPasted = library.Paste();
        await SaveAsync();
        Reload();
        if (!allPasted)
            await DisplayAlertAsync(UiLanguage.Get("Folders"), UiLanguage.Get("A folder cannot be moved into itself."), "OK");
    }

    private async void ChooseSort(object? sender, EventArgs e)
    {
        var options = LibraryViewModel.SortOptions.Select(UiLanguage.Get).ToArray();
        string? selected = await DisplayActionSheetAsync(UiLanguage.Get("Order"), UiLanguage.Get("Cancel"), null, options);
        int index = Array.IndexOf(options, selected);
        if (index >= 0) library.SortIndex = index;
        UpdateToolbar();
    }

    private async void Export(object? sender, EventArgs e)
    {
        if (library.IsRoot) return;
        string title = UiLanguage.Get("Export folder");
        ExportFolder.IsEnabled = false;
        try
        {
            string directory = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "VocaLens-folder.json");
            await using (var stream = File.Create(path))
                await new FolderTransfer(cardLibrary).ExportAsync(library.FolderId, stream);
            await Share.Default.RequestAsync(new ShareFileRequest(title, new ShareFile(path, "application/json")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await DisplayAlertAsync(title, UiLanguage.Get("Could not transfer the folder."), "OK");
        }
        finally { ExportFolder.IsEnabled = true; }
    }

    private async void Import(object? sender, EventArgs e)
    {
        string title = UiLanguage.Get("Import folder");
        ImportFolder.IsEnabled = false;
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title });
            if (file == null) return;
            await using var input = await file.OpenReadAsync();
            var folder = await new FolderTransfer(cardLibrary).ImportAsync(input, library.FolderId);
            await SaveAsync();
            Reload();
            await DisplayAlertAsync(title, folder.Name, "OK");
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException
                                       or InvalidOperationException or InvalidDataException)
        {
            await DisplayAlertAsync(title, UiLanguage.Get("Could not transfer the folder."), "OK");
        }
        finally { ImportFolder.IsEnabled = true; }
    }

    /// <summary>Filters library words to add here.</summary>
    private async void AddWords(object? sender, EventArgs e)
    {
        if (!library.IsRoot) await Navigation.PushAsync(pages.CreatePracticeSetupPage(null, library.FolderId));
    }

    /// <summary>Practice this folder and its subfolders.</summary>
    private async void Practice(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(pages.CreatePracticeSetupPage(library.IsRoot ? null : library.FolderId));
    }

    private async void ChangeDifficulty(object? sender, int rating)
    {
        if (sender is not DifficultyBar { BindingContext: CardItem row } || !library.Items.Contains(row)) return;
        if (cardLibrary.TrySaveDifficulty(row.Primary, rating))
            row.RefreshDifficulty();
        else
            await DisplayAlertAsync(UiLanguage.Get("Difficulty"), UiLanguage.Get("Could not save cards on this device."), "OK");
    }

    private async void OpenItem(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not LibraryItem item) return;
        List.SelectedItem = null;
        if (library.IsSelecting)
        {
            library.Toggle(item);
            UpdateToolbar();
            return;
        }
        if (item is FolderItem folder)
        {
            await Navigation.PushAsync(pages.CreateLibraryPage(folder.Folder.Id));
            return;
        }
        var rows = library.CardRows.ToArray();
        int start = Array.IndexOf(rows, item);
        if (start >= 0) await Navigation.PushAsync(pages.CreateFolderCardPage(library.Deck(rows), start, library.FolderId));
    }
}

/// <summary>Chooses the folder or card row template for library items.</summary>
public sealed class LibraryItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? FolderTemplate { get; set; }
    public DataTemplate? CardTemplate { get; set; }

    /// <inheritdoc/>
    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
        (item is FolderItem ? FolderTemplate : CardTemplate) ?? new DataTemplate(() => new Label());
}
