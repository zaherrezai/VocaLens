using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Storage;

/// <summary>
/// Opens the card library from disk. Every tool call opens it fresh, so changes the app saved
/// in the meantime are always seen.
/// </summary>
internal interface ILibraryAccess
{
    /// <summary>Loads the library for reading. Nothing is locked and nothing is written.</summary>
    ICardLibrary OpenForReading();

    /// <summary>
    /// Loads the library for a change: checks that the app is closed, locks the library and makes a backup.
    /// Dispose the session to release the lock.
    /// </summary>
    LibraryWriteSession OpenForWriting();
}
