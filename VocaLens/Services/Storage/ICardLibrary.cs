using System.Collections.ObjectModel;
using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>
/// The in-memory card library: all cards plus the folder tree they are organized in.
/// A card is stored once and can be linked into several folders. A card that is in no
/// folder is shown in the library root, so nothing becomes invisible.
/// </summary>
internal interface ICardLibrary
{
    ObservableCollection<CardDraft> Cards { get; }
    CardFolder Root { get; }
    /// <summary>False when the saved library could not be opened. Saving is then disabled to protect the files.</summary>
    bool IsReadable { get; }
    /// <summary>Card files that could not be read and are left untouched on disk.</summary>
    int UnreadableCardCount { get; }

    CardFolder? FindFolder(Guid id);
    IReadOnlyList<CardFolder> ChildFolders(Guid folderId);
    /// <summary>All folders below <paramref name="folderId"/>, depth first, with their depth (direct children have depth 0).</summary>
    IReadOnlyList<(CardFolder Folder, int Depth)> Descendants(Guid folderId);
    /// <summary>Folder names from the root to the folder, e.g. "German / Work / Meetings".</summary>
    string PathOf(Guid folderId);
    bool IsSameOrInside(Guid folderId, Guid ancestorId);

    IReadOnlyList<CardDraft> CardsIn(Guid folderId, bool includeSubfolders = false);
    IReadOnlyList<CardFolder> FoldersContaining(CardDraft card);

    bool IsNameAvailable(Guid parentId, string name, Guid? ignoring = null);
    /// <summary>Creates a folder; returns null when the parent already has a folder with that name.</summary>
    CardFolder? CreateFolder(Guid parentId, string name, FolderKind kind = FolderKind.Personal);
    /// <summary>Creates a folder, adding " (2)", " (3)" … when the name is taken.</summary>
    CardFolder CreateUniqueFolder(Guid parentId, string name, FolderKind kind = FolderKind.Personal);
    bool RenameFolder(Guid folderId, string name);
    /// <summary>Moves a folder with everything inside it. Fails when the target is the folder itself or inside it.</summary>
    bool MoveFolder(Guid folderId, Guid newParentId);
    /// <summary>Copies a folder tree. The copies link the same cards; card content is not duplicated.</summary>
    CardFolder? CopyFolder(Guid folderId, Guid newParentId);
    /// <summary>Deletes folders with their subfolders. Cards that are linked nowhere else are deleted too.</summary>
    int DeleteFolders(IEnumerable<Guid> folderIds);

    /// <summary>Adds the card to the library if needed and links it into the folder.</summary>
    void AddCard(CardDraft card, Guid folderId);
    void LinkCard(CardDraft card, Guid folderId);
    /// <summary>Removes the card from one folder. If it was its last folder, it moves to the root.</summary>
    void UnlinkCard(CardDraft card, Guid folderId);
    void DeleteCards(IEnumerable<CardDraft> cards);

    /// <summary>Writes pending changes. Returns false if the library is not readable or the write failed.</summary>
    bool TrySave();
}
