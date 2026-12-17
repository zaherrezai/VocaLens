using System.Collections.ObjectModel;
using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <inheritdoc cref="ICardLibrary"/>
internal sealed class CardLibrary : ICardLibrary
{
    internal const int MaxFolderNameLength = 80;
    private readonly ICardStore store;
    private readonly Dictionary<Guid, CardFolder> folders = [];
    // Cards that were loaded or saved. Links to other ids (e.g. unreadable card files) are kept as they are.
    private HashSet<Guid> knownCardIds = [];

    public CardLibrary(ICardStore store)
    {
        this.store = store;
        Root = new CardFolder { Id = CardFolder.RootId };
        try
        {
            var snapshot = store.Load();
            foreach (var folder in snapshot.Folders) folders[folder.Id] = folder;
            Root = folders.TryGetValue(CardFolder.RootId, out var root) ? root : Root;
            folders[CardFolder.RootId] = Root;
            foreach (var card in snapshot.Cards) Cards.Add(card);
            knownCardIds = snapshot.Cards.Select(card => card.Id).ToHashSet();
            RepairTree();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            IsReadable = false;
            folders[CardFolder.RootId] = Root;
        }
    }

    public ObservableCollection<Card> Cards { get; } = [];
    public CardFolder Root { get; }
    public bool IsReadable { get; } = true;
    /// <inheritdoc/>
    public int UnreadableCardCount => store.UnreadableCardFiles.Count;

    /// <inheritdoc/>
    public CardFolder? FindFolder(Guid id) => folders.GetValueOrDefault(id);

    /// <inheritdoc/>
    public IReadOnlyList<CardFolder> ChildFolders(Guid folderId) => folders.Values
        .Where(folder => folder.ParentId == folderId)
        .OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <inheritdoc/>
    public IReadOnlyList<(CardFolder Folder, int Depth)> Descendants(Guid folderId)
    {
        var result = new List<(CardFolder, int)>();
        void Visit(Guid parent, int depth)
        {
            foreach (var child in ChildFolders(parent))
            {
                result.Add((child, depth));
                Visit(child.Id, depth + 1);
            }
        }
        Visit(folderId, 0);
        return result;
    }

    /// <inheritdoc/>
    public string PathOf(Guid folderId) => string.Join(" / ", Ancestry(folderId).Reverse()
        .Where(folder => !folder.IsRoot).Select(folder => folder.Name));

    /// <inheritdoc/>
    public bool IsSameOrInside(Guid folderId, Guid ancestorId) => Ancestry(folderId).Any(folder => folder.Id == ancestorId);

    /// <inheritdoc/>
    public IReadOnlyList<Card> CardsIn(Guid folderId, bool includeSubfolders = false)
    {
        if (!folders.TryGetValue(folderId, out var folder)) return [];
        var byId = CardsById();
        var ids = includeSubfolders
            ? folder.CardIds.Concat(Descendants(folderId).SelectMany(entry => entry.Folder.CardIds)).Distinct()
            : folder.CardIds;
        return ids.Select(id => byId.GetValueOrDefault(id)).OfType<Card>().ToList();
    }

    /// <inheritdoc/>
    public IReadOnlyList<CardFolder> FoldersContaining(Card card)
    {
        var linked = folders.Values.Where(folder => folder.CardIds.Contains(card.Id)).ToList();
        return linked.Count > 0 || !Cards.Contains(card) ? linked : [Root];
    }

    /// <inheritdoc/>
    public bool IsNameAvailable(Guid parentId, string name, Guid? ignoring = null)
    {
        name = name.Trim();
        return name.Length is > 0 and <= MaxFolderNameLength && !folders.Values.Any(folder =>
            folder.ParentId == parentId && folder.Id != ignoring &&
            folder.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc/>
    public CardFolder? CreateFolder(Guid parentId, string name, FolderKind kind = FolderKind.Personal)
    {
        if (!folders.ContainsKey(parentId) || !IsNameAvailable(parentId, name)) return null;
        var folder = new CardFolder { Name = name.Trim(), ParentId = parentId, Kind = kind };
        folders[folder.Id] = folder;
        return folder;
    }

    /// <inheritdoc/>
    public CardFolder CreateUniqueFolder(Guid parentId, string name, FolderKind kind = FolderKind.Personal)
    {
        if (!folders.ContainsKey(parentId)) parentId = CardFolder.RootId;
        return CreateFolder(parentId, UniqueName(parentId, name), kind)!;
    }

    /// <inheritdoc/>
    public bool RenameFolder(Guid folderId, string name)
    {
        if (!folders.TryGetValue(folderId, out var folder) || folder.IsRoot ||
            !IsNameAvailable(folder.ParentId!.Value, name, folderId)) return false;
        folder.Name = name.Trim();
        return true;
    }

    /// <inheritdoc/>
    public bool MoveFolder(Guid folderId, Guid newParentId)
    {
        if (!folders.TryGetValue(folderId, out var folder) || folder.IsRoot || !folders.ContainsKey(newParentId) ||
            IsSameOrInside(newParentId, folderId)) return false;
        if (folder.ParentId == newParentId) return true;
        folder.Name = UniqueName(newParentId, folder.Name);
        folder.ParentId = newParentId;
        return true;
    }

    /// <inheritdoc/>
    public CardFolder? CopyFolder(Guid folderId, Guid newParentId)
    {
        if (!folders.TryGetValue(folderId, out var source) || source.IsRoot || !folders.ContainsKey(newParentId))
            return null;
        // Read the source tree first so copying a folder into itself cannot loop.
        var tree = Descendants(folderId);
        var copies = new Dictionary<Guid, Guid>();
        var top = new CardFolder
        {
            Name = UniqueName(newParentId, source.Name), ParentId = newParentId, Kind = source.Kind,
            CardIds = [.. source.CardIds]
        };
        folders[top.Id] = top;
        copies[source.Id] = top.Id;
        foreach (var (folder, _) in tree)
        {
            var copy = new CardFolder
            {
                Name = folder.Name, ParentId = copies[folder.ParentId!.Value], Kind = folder.Kind,
                CardIds = [.. folder.CardIds]
            };
            folders[copy.Id] = copy;
            copies[folder.Id] = copy.Id;
        }
        return top;
    }

    /// <inheritdoc/>
    public int DeleteFolders(IEnumerable<Guid> folderIds)
    {
        var removed = folderIds.Where(id => id != CardFolder.RootId && folders.ContainsKey(id))
            .SelectMany(id => Descendants(id).Select(entry => entry.Folder.Id).Prepend(id))
            .ToHashSet();
        var affected = removed.SelectMany(id => folders[id].CardIds).ToHashSet();
        foreach (var id in removed) folders.Remove(id);
        var stillLinked = folders.Values.SelectMany(folder => folder.CardIds).ToHashSet();
        var deleted = Cards.Where(card => affected.Contains(card.Id) && !stillLinked.Contains(card.Id)).ToArray();
        foreach (var card in deleted) Cards.Remove(card);
        return deleted.Length;
    }

    /// <inheritdoc/>
    public void AddCard(Card card, Guid folderId)
    {
        if (!Cards.Contains(card)) Cards.Add(card);
        LinkCard(card, folderId);
    }

    /// <inheritdoc/>
    public void LinkCard(Card card, Guid folderId)
    {
        if (!folders.TryGetValue(folderId, out var folder)) folder = Root;
        if (!folder.CardIds.Contains(card.Id)) folder.CardIds.Add(card.Id);
    }

    /// <inheritdoc/>
    public void UnlinkCard(Card card, Guid folderId)
    {
        if (!folders.TryGetValue(folderId, out var folder)) return;
        folder.CardIds.Remove(card.Id);
        if (!folders.Values.Any(other => other.CardIds.Contains(card.Id))) Root.CardIds.Add(card.Id);
    }

    /// <inheritdoc/>
    public void DeleteCards(IEnumerable<Card> cards)
    {
        foreach (var card in cards.ToArray())
        {
            Cards.Remove(card);
            foreach (var folder in folders.Values) folder.CardIds.Remove(card.Id);
        }
    }

    /// <inheritdoc/>
    public bool TrySave()
    {
        if (!IsReadable) return false;
        RepairTree();
        try
        {
            store.Save(Cards, folders.Values);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    /// <summary>
    /// Keeps the tree valid even when cards were added or removed directly through <see cref="Cards"/>:
    /// drops links to deleted cards, puts unlinked cards in the root and reattaches lost folders.
    /// </summary>
    private void RepairTree()
    {
        var present = Cards.Select(card => card.Id).ToHashSet();
        foreach (var folder in folders.Values)
        {
            folder.CardIds = folder.CardIds.Distinct()
                .Where(id => present.Contains(id) || !knownCardIds.Contains(id)).ToList();
            if (!folder.IsRoot && (folder.ParentId is not { } parent || !folders.ContainsKey(parent) ||
                IsSameOrInside(parent, folder.Id)))
                folder.ParentId = CardFolder.RootId;
        }
        var linked = folders.Values.SelectMany(folder => folder.CardIds).ToHashSet();
        foreach (var card in Cards.Where(card => !linked.Contains(card.Id))) Root.CardIds.Add(card.Id);
        knownCardIds = present;
    }

    private IEnumerable<CardFolder> Ancestry(Guid folderId)
    {
        var visited = new HashSet<Guid>();
        for (var current = FindFolder(folderId); current != null && visited.Add(current.Id);
             current = current.ParentId is { } parent ? FindFolder(parent) : null)
            yield return current;
    }

    private Dictionary<Guid, Card> CardsById()
    {
        var result = new Dictionary<Guid, Card>();
        foreach (var card in Cards) result.TryAdd(card.Id, card);
        return result;
    }

    private string UniqueName(Guid parentId, string name)
    {
        name = name.Trim();
        if (name.Length > MaxFolderNameLength) name = name[..MaxFolderNameLength].TrimEnd();
        if (name.Length == 0) name = "Folder";
        string candidate = name;
        for (int suffix = 2; !IsNameAvailable(parentId, candidate); suffix++)
        {
            string ending = $" ({suffix})";
            candidate = (name.Length + ending.Length > MaxFolderNameLength
                ? name[..(MaxFolderNameLength - ending.Length)].TrimEnd() : name) + ending;
        }
        return candidate;
    }
}
