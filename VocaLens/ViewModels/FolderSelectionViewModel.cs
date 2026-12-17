using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.ViewModels;

/// <summary>One row of the "add to folder" checklist: a word with all its language variants.</summary>
internal sealed class CardChoice(Card[] cards) : BaseViewModel
{
    private bool isSelected;

    /// <summary>All saved variants of this word (one per translation language).</summary>
    internal Card[] Cards { get; } = cards;

    /// <summary>The word as shown in the list.</summary>
    public string Text => Cards[0].DisplayText;

    /// <summary>True when the row is checked.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (isSelected == value) return;
            isSelected = value;
            OnPropertyChanged(nameof(IsSelected));
        }
    }
}

/// <summary>Checklist of filtered cards; the checked ones are added to a folder.</summary>
internal sealed class FolderSelectionViewModel : BaseViewModel
{
    private readonly ICardLibrary library;
    private readonly Guid folderId;

    /// <summary>Groups <paramref name="cards"/> by word so each word is one row.</summary>
    internal FolderSelectionViewModel(ICardLibrary library, Guid folderId, IReadOnlyList<Card> cards)
    {
        this.library = library;
        this.folderId = folderId;
        Choices = cards.GroupBy(CardIdentity.WordKey).Select(group => new CardChoice(group.ToArray())).ToList();
        foreach (var choice in Choices)
            choice.PropertyChanged += (_, _) => SelectionChanged();
    }

    /// <summary>The rows of the checklist.</summary>
    public IReadOnlyList<CardChoice> Choices { get; }

    /// <summary>Page title, for example "Add to Lektion 01".</summary>
    public string Title => $"Add to {library.FindFolder(folderId)?.Name}";

    /// <summary>How many rows are checked.</summary>
    public int SelectedCount => Choices.Count(choice => choice.IsSelected);

    /// <summary>True when every row is checked.</summary>
    public bool AllSelected => Choices.Count > 0 && SelectedCount == Choices.Count;

    /// <summary>Text of the select-all button: "Select all" or "Clear selection".</summary>
    public string SelectAllText => UiLanguage.Get(AllSelected ? "Clear selection" : "Select all");

    /// <summary>Text of the add button with the number of checked rows.</summary>
    public string AddText => $"{UiLanguage.Get("Add")} ({SelectedCount})";

    /// <summary>True when at least one row is checked.</summary>
    public bool CanAdd => SelectedCount > 0;

    /// <summary>Checks every row, or clears all rows when every row is already checked.</summary>
    internal void SelectAllOrNone()
    {
        bool select = !AllSelected;
        foreach (var choice in Choices) choice.IsSelected = select;
    }

    /// <summary>Links the checked words to the folder (the most complete card per language) and saves.</summary>
    internal bool AddSelectedCards()
    {
        foreach (var choice in Choices.Where(choice => choice.IsSelected))
            foreach (var variant in choice.Cards.GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase))
                library.LinkCard(CardIdentity.MostComplete(variant), folderId);
        return library.TrySave();
    }

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectAllText));
        OnPropertyChanged(nameof(AddText));
        OnPropertyChanged(nameof(CanAdd));
    }
}
