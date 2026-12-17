using System.Text.Json;
using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>
/// Stores every card in its own JSON file and the folder tree in a small index:
/// <code>
/// library/
///   folders.json        folder tree (id, name, parent, linked card ids)
///   cards/{id}.json     one file per card
/// </code>
/// Only cards whose content changed are rewritten on save.
/// </summary>
internal sealed class FileCardStore : ICardStore
{
    private const int IndexVersion = 1;
    private readonly string libraryDirectory;
    private readonly string cardsDirectory;
    private readonly string indexPath;
    private readonly string legacyPath;
    private readonly Func<IReadOnlyList<string>> legacyFolderNames;
    // Last JSON written or read per card, used to skip unchanged cards on save.
    private readonly Dictionary<Guid, string> savedCards = [];
    private readonly List<string> unreadableCardFiles = [];

    internal FileCardStore(string appDataDirectory, Func<IReadOnlyList<string>> legacyFolderNames)
    {
        libraryDirectory = Path.Combine(appDataDirectory, "library");
        cardsDirectory = Path.Combine(libraryDirectory, "cards");
        indexPath = Path.Combine(libraryDirectory, "folders.json");
        legacyPath = Path.Combine(appDataDirectory, "cards.json");
        this.legacyFolderNames = legacyFolderNames;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> UnreadableCardFiles => unreadableCardFiles;

    /// <inheritdoc/>
    public LibrarySnapshot Load()
    {
        savedCards.Clear();
        unreadableCardFiles.Clear();
        if (!File.Exists(indexPath))
            return File.Exists(legacyPath) ? MigrateLegacyLibrary() : new LibrarySnapshot([], [NewRoot()]);

        List<CardFolder> folders;
        try
        {
            folders = JsonSerializer.Deserialize<FolderIndex>(File.ReadAllText(indexPath))?.Folders
                ?? throw new LibraryStorageException("The folder index is empty.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new LibraryStorageException("The folder index could not be read.", ex);
        }

        var cards = new List<Card>();
        if (Directory.Exists(cardsDirectory))
        {
            foreach (string file in Directory.EnumerateFiles(cardsDirectory, "*.json"))
            {
                try
                {
                    string json = File.ReadAllText(file);
                    var card = JsonSerializer.Deserialize<Card>(json);
                    if (card == null || Path.GetFileNameWithoutExtension(file) != FileName(card.Id))
                        throw new JsonException("The card id does not match its file name.");
                    cards.Add(card);
                    savedCards[card.Id] = json;
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    unreadableCardFiles.Add(file);
                }
            }
        }
        if (!folders.Any(folder => folder.Id == CardFolder.RootId)) folders.Insert(0, NewRoot());
        return new LibrarySnapshot(cards, folders);
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyCollection<Card> cards, IReadOnlyCollection<CardFolder> folders)
    {
        Directory.CreateDirectory(cardsDirectory);
        var current = new HashSet<Guid>();
        foreach (var card in cards)
        {
            if (!current.Add(card.Id)) continue;
            string json = JsonSerializer.Serialize(card);
            if (savedCards.TryGetValue(card.Id, out string? saved) && saved == json) continue;
            WriteAtomically(CardPath(card.Id), json);
            savedCards[card.Id] = json;
        }

        // The index is written after the cards so that a crash never leaves links to missing files.
        WriteAtomically(indexPath, JsonSerializer.Serialize(new FolderIndex(IndexVersion, folders.ToList())));

        foreach (var removed in savedCards.Keys.Where(id => !current.Contains(id)).ToArray())
        {
            File.Delete(CardPath(removed));
            savedCards.Remove(removed);
        }
    }

    private LibrarySnapshot MigrateLegacyLibrary()
    {
        List<Card> legacyCards;
        try
        {
            legacyCards = JsonSerializer.Deserialize<List<Card>>(File.ReadAllText(legacyPath)) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new LibraryStorageException("The saved library could not be read.", ex);
        }

        var snapshot = LegacyLibraryMigration.Convert(legacyCards, legacyFolderNames());
        Save(snapshot.Cards, snapshot.Folders);

        // Keep the old file as a backup instead of deleting it.
        string backup = legacyPath + ".backup";
        if (File.Exists(backup)) backup = $"{legacyPath}.{DateTime.Now:yyyyMMddHHmmss}.backup";
        File.Move(legacyPath, backup);
        return snapshot;
    }

    private static CardFolder NewRoot() => new() { Id = CardFolder.RootId, Name = "", ParentId = null };

    private string CardPath(Guid id) => Path.Combine(cardsDirectory, FileName(id) + ".json");

    private static string FileName(Guid id) => id.ToString("N");

    private static void WriteAtomically(string path, string content)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, path, true);
    }

    /// <summary>Content of folders.json.</summary>
    private sealed record FolderIndex(int Version, List<CardFolder> Folders);
}
