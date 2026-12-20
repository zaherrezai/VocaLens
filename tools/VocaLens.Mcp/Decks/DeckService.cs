using ModelContextProtocol;
using VocaLens.Mcp.Cards;
using VocaLens.Mcp.Storage;
using VocaLens.Models;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Decks;

/// <inheritdoc cref="IDeckService"/>
internal sealed class DeckService : IDeckService
{
    private readonly ILibraryAccess libraryAccess;

    /// <summary>Creates the deck service.</summary>
    public DeckService(ILibraryAccess libraryAccess)
    {
        this.libraryAccess = libraryAccess;
    }

    /// <inheritdoc/>
    public List<DeckInfo> GetDecks()
    {
        ICardLibrary library = libraryAccess.OpenForReading();
        var result = new List<DeckInfo> { ToInfo(library, library.Root) };
        foreach ((CardFolder folder, int _) in library.Descendants(CardFolder.RootId))
        {
            result.Add(ToInfo(library, folder));
        }
        return result;
    }

    /// <inheritdoc/>
    public DeckInfo CreateDeck(string name, string? parentDeckId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("The deck name must not be empty.");
        }
        if (name.Trim().Length > CardLibrary.MaxFolderNameLength)
        {
            throw new McpException($"The deck name can have at most {CardLibrary.MaxFolderNameLength} characters.");
        }

        using LibraryWriteSession session = libraryAccess.OpenForWriting();
        ICardLibrary library = session.Library;
        CardFolder parent = CardService.FindDeck(library, parentDeckId);

        CardFolder? existing = library.ChildFolders(parent.Id)
            .FirstOrDefault(folder => folder.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            throw new McpException($"A deck named \"{existing.Name}\" already exists there (id {existing.Id}).");
        }

        CardFolder deck = library.CreateFolder(parent.Id, name.Trim())
            ?? throw new McpException("The deck could not be created.");
        session.Save();
        return ToInfo(library, deck);
    }

    private static DeckInfo ToInfo(ICardLibrary library, CardFolder folder)
    {
        return new DeckInfo
        {
            Id = folder.Id.ToString(),
            Name = folder.IsRoot ? "All cards" : folder.Name,
            Path = library.PathOf(folder.Id),
            ParentId = folder.ParentId?.ToString(),
            CardCount = library.CardsIn(folder.Id).Count,
            TotalCardCount = folder.IsRoot ? library.Cards.Count : library.CardsIn(folder.Id, true).Count,
            IsProtected = folder.IsRoot
        };
    }
}
