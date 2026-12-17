using System.Text.Json;
using System.Text.Json.Nodes;
using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>
/// Converts the old flat library (one cards.json file, folder names stored on each card)
/// into the folder tree. Every old folder name becomes a top-level folder and no card is dropped.
/// </summary>
internal static class LegacyLibraryMigration
{
    // Names the old version used for cards without a real folder. Those cards go to the library root.
    private static readonly HashSet<string> RootNames = new(StringComparer.OrdinalIgnoreCase) { "Earlier cards", "Unfiled" };

    /// <summary>Converts the old flat card list into the folder tree. No card is dropped.</summary>
    internal static LibrarySnapshot Convert(IReadOnlyList<Card> legacyCards, IReadOnlyList<string> legacyFolderNames)
    {
        var root = new CardFolder { Id = CardFolder.RootId, ParentId = null };
        var folders = new List<CardFolder> { root };
        var byName = new Dictionary<string, CardFolder>(StringComparer.OrdinalIgnoreCase);
        var scanNames = legacyCards.SelectMany(card => card.ScanFolders ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

        CardFolder FolderFor(string name)
        {
            name = name.Trim();
            if (name.Length == 0 || RootNames.Contains(name)) return root;
            if (byName.TryGetValue(name, out var existing)) return existing;
            var folder = new CardFolder
            {
                Name = name, ParentId = CardFolder.RootId,
                Kind = scanNames.Contains(name) ? FolderKind.Scan : FolderKind.Personal
            };
            byName[name] = folder;
            folders.Add(folder);
            return folder;
        }

        // Keep empty folders the user created in the old version.
        foreach (string name in legacyFolderNames) FolderFor(name);

        var cards = new List<Card>();
        var usedIds = new HashSet<Guid>();
        foreach (var original in legacyCards)
        {
            // Old libraries could contain the same id twice; give the copy a new id instead of losing it.
            var card = usedIds.Add(original.Id) ? original : WithNewId(original, usedIds);
            var names = (card.ScanFolders ?? []).Concat(card.Categories ?? []).ToArray();
            var targets = names.Select(FolderFor).Distinct().ToList();
            if (targets.Count == 0) targets.Add(root);
            foreach (var folder in targets)
                if (!folder.CardIds.Contains(card.Id)) folder.CardIds.Add(card.Id);
            card.ScanFolders = null;
            card.Categories = null;
            cards.Add(card);
        }
        return new LibrarySnapshot(cards, folders);
    }

    private static Card WithNewId(Card card, HashSet<Guid> usedIds)
    {
        var node = JsonSerializer.SerializeToNode(card)!.AsObject();
        Guid id;
        do id = Guid.NewGuid(); while (!usedIds.Add(id));
        node[nameof(Card.Id)] = id;
        return node.Deserialize<Card>()!;
    }
}
