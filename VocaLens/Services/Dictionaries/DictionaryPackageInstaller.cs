using System.IO.Compression;
using Microsoft.Data.Sqlite;
using VocaLens.Models;
using VocaLens.Services.Packages;

namespace VocaLens.Services.Dictionaries;

/// <summary>Installs and removes dictionary packages.</summary>
internal interface IDictionaryPackageInstaller
{
    Task<string> EnsureInstalledAsync(ResourcePackageDefinition package,
        IProgress<PackageProgress>? downloadProgress = null,
        IProgress<long>? importProgress = null,
        CancellationToken cancellationToken = default);
    Task RemoveAsync(ResourcePackageDefinition package);
}

/// <summary>Downloads or unpacks dictionary packages and checks that the database is valid.</summary>
internal sealed class DictionaryPackageInstaller : IDictionaryPackageInstaller
{
    private readonly IResourcePackageManager packages;
    private readonly IDictionaryInstaller importer;

    internal DictionaryPackageInstaller() : this(ResourcePackageManager.Default, new JsonlDictionaryImporter()) { }

    /// <summary>True when the dictionary package is installed and its database exists.</summary>
    internal static bool IsInstalled(ResourcePackageDefinition package)
    {
        string source = ResourcePackageManager.GetPackagePath(package);
        string database = Path.Combine(Path.GetDirectoryName(source)!, "dictionary.db");
        // A packed database (dictionary.db.gz) is deleted after unpacking, so only the database counts.
        if (IsPackedDatabase(package)) return File.Exists(database);
        return File.Exists(source) && File.Exists(database);
    }

    /// <summary>True when the package file is a gzip-packed SQLite database instead of word lines.</summary>
    private static bool IsPackedDatabase(ResourcePackageDefinition package) =>
        package.FileName.Equals("dictionary.db.gz", StringComparison.OrdinalIgnoreCase);

    public DictionaryPackageInstaller(IResourcePackageManager packages, IDictionaryInstaller importer)
    {
        this.packages = packages;
        this.importer = importer;
    }

    /// <inheritdoc/>
    public async Task<string> EnsureInstalledAsync(ResourcePackageDefinition package,
        IProgress<PackageProgress>? downloadProgress = null, IProgress<long>? importProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (package.Type != ResourcePackageType.Dictionary || string.IsNullOrWhiteSpace(package.SourceLanguage) ||
            string.IsNullOrWhiteSpace(package.TargetLanguage))
            throw new ArgumentException("A dictionary package requires source and target languages.", nameof(package));

        if (IsPackedDatabase(package))
            return await InstallPackedDatabaseAsync(package, downloadProgress, cancellationToken);

        string source = await packages.EnsureInstalledAsync(package, downloadProgress, cancellationToken);
        if (package.FileName.Equals("dictionary.db", StringComparison.OrdinalIgnoreCase))
        {
            if (!await IsValidDatabaseAsync(source, package, cancellationToken))
                throw new InvalidDataException($"Dictionary package {package.Id} is not a valid VocaLens database.");
            return source;
        }
        string database = Path.Combine(Path.GetDirectoryName(source)!, "dictionary.db");
        if (File.Exists(database))
        {
            if (await IsValidDatabaseAsync(database, package, cancellationToken)) return database;
            File.Delete(database);
        }
        await using Stream input = File.OpenRead(source);
        if (package.FileName.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            await using var gzip = new GZipStream(input, CompressionMode.Decompress);
            await importer.ImportJsonLinesAsync(gzip, database, package.SourceLanguage, package.TargetLanguage,
                importProgress, cancellationToken);
        }
        else
        {
            await importer.ImportJsonLinesAsync(input, database, package.SourceLanguage, package.TargetLanguage,
                importProgress, cancellationToken);
        }
        return database;
    }

    /// <summary>
    /// Downloads a gzip-packed database (or copies it from the app files when bundled),
    /// unpacks it to dictionary.db, checks it, and deletes the packed file to save space.
    /// </summary>
    private async Task<string> InstallPackedDatabaseAsync(ResourcePackageDefinition package,
        IProgress<PackageProgress>? downloadProgress, CancellationToken token)
    {
        string database = Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!, "dictionary.db");
        if (File.Exists(database) && await IsValidDatabaseAsync(database, package, token, checkAllPages: false)) return database;

        // Step 1: get the packed file (the download is checked with SHA-256).
        string packed = await packages.EnsureInstalledAsync(package, downloadProgress, token);

        // Step 2: unpack it next to the packed file.
        string partial = database + ".partial";
        try
        {
            await Task.Run(async () =>
            {
                await using var input = File.OpenRead(packed);
                await using var gzip = new GZipStream(input, CompressionMode.Decompress);
                await using var output = File.Create(partial);
                await gzip.CopyToAsync(output, token);
            }, token);
            // The database passed a full SQLite check before it was packed.
            if (!await IsValidDatabaseAsync(partial, package, token, checkAllPages: false))
                throw new InvalidDataException("The dictionary failed SQLite validation.");
            File.Move(partial, database, overwrite: true);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }

        // Step 3: the packed file is not needed any more.
        File.Delete(packed);
        return database;
    }

    private static async Task<bool> IsValidDatabaseAsync(string path, ResourcePackageDefinition package,
        CancellationToken token, bool checkAllPages = true)
    {
        try
        {
            await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            await connection.OpenAsync(token);
            if (checkAllPages)
            {
                await using var check = connection.CreateCommand();
                check.CommandText = "PRAGMA quick_check";
                if (!string.Equals(await check.ExecuteScalarAsync(token) as string, "ok", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            await using var metadata = connection.CreateCommand();
            metadata.CommandText = "SELECT key,value FROM metadata WHERE key IN ('sourceLanguage','targetLanguage')";
            string? source = null;
            string? target = null;
            await using var reader = await metadata.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                if (reader.GetString(0) == "sourceLanguage") source = reader.GetString(1);
                else target = reader.GetString(1);
            }
            return source == package.SourceLanguage && target == package.TargetLanguage;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(ResourcePackageDefinition package)
    {
        string source = ResourcePackageManager.GetPackagePath(package);
        string database = Path.Combine(Path.GetDirectoryName(source)!, "dictionary.db");
        if (File.Exists(database)) File.Delete(database);
        await packages.RemoveAsync(package);
    }
}
