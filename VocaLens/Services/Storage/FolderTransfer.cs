using System.Text.Json;
using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>
/// Shareable folder file. Version 1 files (one folder, no subfolders) can still be imported.
/// </summary>
internal sealed record FolderFile(int Version, string Name, List<Card> Cards, List<FolderFile>? Folders = null);

/// <summary>Exports a folder tree to a file and imports it back into any folder.</summary>
internal sealed class FolderTransfer(ICardLibrary library)
{
    internal const int CurrentVersion = 2;
    private const int MaxDepth = 64;

    /// <summary>Writes a folder with its subfolders and cards as JSON.</summary>
    internal async Task ExportAsync(Guid folderId, Stream output)
    {
        var folder = library.FindFolder(folderId) ?? throw new InvalidOperationException("Unknown folder.");
        await JsonSerializer.SerializeAsync(output, Export(folder));
    }

    /// <summary>Imports the file as a new subfolder of <paramref name="parentId"/> and returns it.</summary>
    /// <exception cref="InvalidDataException">The file is not a valid VocaLens folder.</exception>
    internal async Task<CardFolder> ImportAsync(Stream input, Guid parentId)
    {
        var data = await JsonSerializer.DeserializeAsync<FolderFile>(input);
        if (data is not { Version: 1 or CurrentVersion } || !IsValid(data, 0)) throw new InvalidDataException();

        var existing = library.Cards.GroupBy(card => card.Id).ToDictionary(group => group.Key, group => group.First());
        return Import(data, parentId, existing);
    }

    private FolderFile Export(CardFolder folder) => new(CurrentVersion, folder.Name,
        library.CardsIn(folder.Id).ToList(),
        library.ChildFolders(folder.Id).Select(Export).ToList());

    private CardFolder Import(FolderFile data, Guid parentId, Dictionary<Guid, Card> existing)
    {
        var folder = library.CreateUniqueFolder(parentId, data.Name);
        foreach (var card in data.Cards)
        {
            if (!existing.TryGetValue(card.Id, out var target))
            {
                target = library.Cards.FirstOrDefault(entry => CardIdentity.Matches(entry, card.CardType,
                    card.SourceLanguage, card.TranslationLanguage, card.OriginalText));
                if (target == null)
                {
                    card.ScanFolders = null;
                    card.Categories = null;
                    library.Cards.Add(card);
                    target = card;
                }
                existing[card.Id] = target;
            }
            library.LinkCard(target, folder.Id);
        }
        foreach (var child in data.Folders ?? []) Import(child, folder.Id, existing);
        return folder;
    }

    private static bool IsValid(FolderFile? data, int depth) =>
        data != null && depth <= MaxDepth && !string.IsNullOrWhiteSpace(data.Name) &&
        data.Name.Trim().Length <= CardLibrary.MaxFolderNameLength && data.Cards != null &&
        data.Cards.All(card => card != null && card.Id != Guid.Empty && !string.IsNullOrWhiteSpace(card.OriginalText) &&
            card.WordIndexes != null && card.Examples != null && card.Synonyms != null && card.Antonyms != null &&
            card.Tags != null && card.Prepositions != null) &&
        (data.Folders ?? []).All(child => IsValid(child, depth + 1));
}
