using ModelContextProtocol;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Storage;

/// <summary>An open library that may be changed. Holds the write lock until it is disposed.</summary>
internal sealed class LibraryWriteSession : IDisposable
{
    private readonly FileStream lockFile;

    /// <summary>Creates a session for a loaded library and its held lock.</summary>
    public LibraryWriteSession(ICardLibrary library, FileStream lockFile, string backupFile)
    {
        Library = library;
        BackupFile = backupFile;
        this.lockFile = lockFile;
    }

    /// <summary>The loaded library.</summary>
    public ICardLibrary Library { get; }

    /// <summary>The backup that was written before this change.</summary>
    public string BackupFile { get; }

    /// <summary>Writes all changes to disk.</summary>
    public void Save()
    {
        if (!Library.TrySave())
        {
            throw new McpException($"The library could not be saved. Nothing was lost; a backup is at {BackupFile}.");
        }
    }

    /// <summary>Releases the write lock.</summary>
    public void Dispose()
    {
        lockFile.Dispose();
    }
}
