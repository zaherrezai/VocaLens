using System.IO.Compression;

namespace VocaLens.Mcp.Storage;

/// <summary>
/// Zips the whole library folder into "mcp-backups" before every change.
/// Only the newest <see cref="BackupsToKeep"/> copies are kept so the disk does not fill up.
/// </summary>
internal sealed class LibraryBackup : ILibraryBackup
{
    /// <summary>How many backup files are kept.</summary>
    internal const int BackupsToKeep = 30;

    private readonly LibraryPaths paths;

    /// <summary>Creates the backup service.</summary>
    public LibraryBackup(LibraryPaths paths)
    {
        this.paths = paths;
    }

    /// <inheritdoc/>
    public string CreateBackup()
    {
        Directory.CreateDirectory(paths.BackupDirectory);

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        string backupFile = Path.Combine(paths.BackupDirectory, $"library-{stamp}.zip");
        // Two changes in the same millisecond get a number at the end.
        for (int number = 2; File.Exists(backupFile); number++)
        {
            backupFile = Path.Combine(paths.BackupDirectory, $"library-{stamp}-{number}.zip");
        }
        ZipFile.CreateFromDirectory(paths.LibraryDirectory, backupFile, CompressionLevel.Fastest, false);

        DeleteOldBackups();
        return backupFile;
    }

    private void DeleteOldBackups()
    {
        List<string> files = Directory.GetFiles(paths.BackupDirectory, "library-*.zip")
            .OrderByDescending(file => file)
            .ToList();

        for (int i = BackupsToKeep; i < files.Count; i++)
        {
            File.Delete(files[i]);
        }
    }
}
