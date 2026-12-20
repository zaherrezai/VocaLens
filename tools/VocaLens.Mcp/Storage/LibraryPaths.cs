using ModelContextProtocol;

namespace VocaLens.Mcp.Storage;

/// <summary>
/// The folders and files the server works with. The data folder is the app's data folder,
/// the one that contains "library\folders.json".
/// </summary>
internal sealed class LibraryPaths
{
    /// <summary>The app id from VocaLens.csproj. Windows keeps the app data in a folder with this name.</summary>
    private const string AppId = "com.companyname.vocalens";

    /// <summary>Creates the paths for a known data folder (null when none was found).</summary>
    public LibraryPaths(string? dataDirectory)
    {
        DataDirectory = dataDirectory;
    }

    /// <summary>The app data folder, or null when it was not found.</summary>
    public string? DataDirectory { get; }

    /// <summary>The library folder with folders.json and the cards folder.</summary>
    public string LibraryDirectory => Path.Combine(RequireDataDirectory(), "library");

    /// <summary>The folder index of the library.</summary>
    public string FolderIndexFile => Path.Combine(LibraryDirectory, "folders.json");

    /// <summary>Where a zip copy of the library is saved before each change.</summary>
    public string BackupDirectory => Path.Combine(RequireDataDirectory(), "mcp-backups");

    /// <summary>A small file that is locked while a change is written, so two writers never mix.</summary>
    public string LockFile => Path.Combine(RequireDataDirectory(), "mcp.lock");

    /// <summary>True when the data folder and its library were found.</summary>
    public bool LibraryExists => DataDirectory != null && File.Exists(Path.Combine(DataDirectory, "library", "folders.json"));

    /// <summary>
    /// Finds the data folder. Order: the "--data" argument, the VOCALENS_DATA environment variable,
    /// the folder above the server (where the app installs it), then the app's usual folder under %LOCALAPPDATA%.
    /// </summary>
    public static LibraryPaths Find(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--data")
            {
                return new LibraryPaths(args[i + 1]);
            }
        }

        string? fromEnvironment = Environment.GetEnvironmentVariable("VOCALENS_DATA");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return new LibraryPaths(fromEnvironment);
        }

        // The app copies this server into "<data folder>\mcp\", so the data folder is usually one level up.
        string? besideApp = FindDataFolderAboveServer();
        if (besideApp != null)
        {
            return new LibraryPaths(besideApp);
        }

        return new LibraryPaths(FindAppDataFolder());
    }

    /// <summary>Returns the parent of the server's own folder when it holds a VocaLens library.</summary>
    private static string? FindDataFolderAboveServer()
    {
        DirectoryInfo? parent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (parent == null)
        {
            return null;
        }
        return File.Exists(Path.Combine(parent.FullName, "library", "folders.json")) ? parent.FullName : null;
    }

    /// <summary>Throws a clear error when the library cannot be used.</summary>
    public void EnsureLibraryExists()
    {
        if (DataDirectory == null)
        {
            throw new McpException(
                "The VocaLens data folder was not found. Start VocaLens once on this computer, " +
                "or start the server with --data \"<folder that contains library\\folders.json>\".");
        }

        if (!File.Exists(Path.Combine(DataDirectory, "library", "folders.json")))
        {
            throw new McpException(
                $"No VocaLens library was found in {DataDirectory}. Open VocaLens once so it creates library\\folders.json.");
        }
    }

    /// <summary>Looks for %LOCALAPPDATA%\&lt;publisher&gt;\com.companyname.vocalens\Data with a library in it.</summary>
    private static string? FindAppDataFolder()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData) || !Directory.Exists(localAppData))
        {
            return null;
        }

        foreach (string publisherFolder in Directory.EnumerateDirectories(localAppData))
        {
            string candidate = Path.Combine(publisherFolder, AppId, "Data");
            if (File.Exists(Path.Combine(candidate, "library", "folders.json")))
            {
                return candidate;
            }
        }

        return null;
    }

    private string RequireDataDirectory()
    {
        EnsureLibraryExists();
        return DataDirectory!;
    }
}
