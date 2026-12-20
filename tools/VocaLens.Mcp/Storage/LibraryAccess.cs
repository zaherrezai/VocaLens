using ModelContextProtocol;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Storage;

/// <summary>Opens the library with the same storage code the app uses.</summary>
internal sealed class LibraryAccess : ILibraryAccess
{
    /// <summary>How long to wait for another writer to finish.</summary>
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly LibraryPaths paths;
    private readonly IAppProcessCheck appProcessCheck;
    private readonly ILibraryBackup backup;

    /// <summary>Creates the library access.</summary>
    public LibraryAccess(LibraryPaths paths, IAppProcessCheck appProcessCheck, ILibraryBackup backup)
    {
        this.paths = paths;
        this.appProcessCheck = appProcessCheck;
        this.backup = backup;
    }

    /// <inheritdoc/>
    public ICardLibrary OpenForReading()
    {
        return Load();
    }

    /// <inheritdoc/>
    public LibraryWriteSession OpenForWriting()
    {
        paths.EnsureLibraryExists();

        if (appProcessCheck.IsAppRunning())
        {
            throw new McpException(
                "VocaLens is open. Please close the VocaLens app first, then try again. " +
                "The app keeps the cards in memory and would overwrite changes made while it is open. " +
                "Reading cards works while the app is open.");
        }

        FileStream lockFile = AcquireLock();
        try
        {
            ICardLibrary library = Load();
            string backupFile = backup.CreateBackup();
            return new LibraryWriteSession(library, lockFile, backupFile);
        }
        catch
        {
            lockFile.Dispose();
            throw;
        }
    }

    private ICardLibrary Load()
    {
        paths.EnsureLibraryExists();

        // The app migrates old data on first start; here the library always exists already.
        var store = new FileCardStore(paths.DataDirectory!, () => new List<string>());
        var library = new CardLibrary(store);
        if (!library.IsReadable)
        {
            throw new McpException("The VocaLens library could not be read (folders.json is damaged). Nothing was changed.");
        }
        return library;
    }

    private FileStream AcquireLock()
    {
        DateTime giveUpAt = DateTime.UtcNow + LockTimeout;
        while (true)
        {
            try
            {
                return new FileStream(paths.LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                if (DateTime.UtcNow > giveUpAt)
                {
                    throw new McpException("Another change to the library is still running. Please try again in a moment.");
                }
                Thread.Sleep(200);
            }
        }
    }
}
