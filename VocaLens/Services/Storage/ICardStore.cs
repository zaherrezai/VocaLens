using VocaLens.Models;

namespace VocaLens.Services.Storage;

/// <summary>Everything that is persisted for the card library.</summary>
internal sealed record LibrarySnapshot(List<Card> Cards, List<CardFolder> Folders);

/// <summary>
/// Reads and writes the card library. Implementations only deal with files; all tree and
/// membership rules live in <see cref="ICardLibrary"/>.
/// </summary>
internal interface ICardStore
{
    /// <summary>Card files that exist on disk but could not be read. They are never overwritten or deleted.</summary>
    IReadOnlyList<string> UnreadableCardFiles { get; }

    /// <summary>Loads the library, migrating the old single-file format on first start.</summary>
    /// <exception cref="LibraryStorageException">The folder index exists but cannot be read.</exception>
    LibrarySnapshot Load();

    /// <summary>Writes changed cards, removes deleted cards and replaces the folder index.</summary>
    void Save(IReadOnlyCollection<Card> cards, IReadOnlyCollection<CardFolder> folders);
}

/// <summary>The saved library exists but cannot be read.</summary>
internal sealed class LibraryStorageException(string message, Exception? inner = null) : Exception(message, inner);
