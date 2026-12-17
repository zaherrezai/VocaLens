using VocaLens.Models;
using VocaLens.Services;

namespace VocaLens.ViewModels;

/// <summary>One row in a library folder: either a subfolder or a card.</summary>
internal abstract class LibraryItem : BaseViewModel
{
    private bool selected;

    public abstract string Title { get; }
    public abstract string Subtitle { get; }

    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            OnPropertyChanged(nameof(Selected));
            OnPropertyChanged(nameof(RowColor));
        }
    }

    public Color RowColor => (Application.Current?.Resources[Selected ? "ThemeSoft" : "ThemeSurface"] as Color)
        ?? Colors.Transparent;
}

/// <summary>A subfolder row in a library folder.</summary>
internal sealed class FolderItem(CardFolder folder, int folderCount, int cardCount) : LibraryItem
{
    internal CardFolder Folder { get; } = folder;
    /// <inheritdoc/>
    public override string Title => Folder.Name;
    /// <inheritdoc/>
    public override string Subtitle => folderCount > 0
        ? $"{folderCount} {UiLanguage.Get("Folders")} · {cardCount} {UiLanguage.Get("Cards")}"
        : $"{cardCount} {UiLanguage.Get("Cards")}";
}

/// <summary>A card row. Variants of the same word in other target languages are shown as one row.</summary>
internal sealed class CardItem(Card[] members) : LibraryItem
{
    internal Card[] Members { get; } = members;
    internal Card Primary => CardIdentity.MostComplete(Members);
    /// <inheritdoc/>
    public override string Title => Primary.DisplayText;
    /// <inheritdoc/>
    public override string Subtitle => $"{Primary.SourceLanguage.ToUpperInvariant()} → {string.Join(" / ",
        Members.Select(card => card.TranslationLanguage.ToUpperInvariant()).Distinct())}";
    public int DifficultyIndex => Primary.ReviewDifficulty ?? 0;
    /// <summary>Updates the difficulty bar after the rating changed.</summary>
    internal void RefreshDifficulty() => OnPropertyChanged(nameof(DifficultyIndex));
}
