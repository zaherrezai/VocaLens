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
        return File.Exists(source) && File.Exists(Path.Combine(Path.GetDirectoryName(source)!, "dictionary.db"));
    }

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

        if (package.Bundled && package.FileName.Equals("dictionary.db.gz", StringComparison.OrdinalIgnoreCase))
            return await Task.Run(() => ExtractBundledDatabaseAsync(package, cancellationToken), cancellationToken);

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

    private static async Task<string> ExtractBundledDatabaseAsync(ResourcePackageDefinition package, CancellationToken token)
    {
        string database = Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!, "dictionary.db");
        if (File.Exists(database) && await IsValidDatabaseAsync(database, package, token, checkAllPages: false)) return database;
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        string partial = database + ".partial";
        try
        {
            await using var bundled = await FileSystem.OpenAppPackageFileAsync(package.BundledAssetPath ?? package.FileName);
            await using var gzip = new GZipStream(bundled, CompressionMode.Decompress);
            await using (var output = File.Create(partial))
                await gzip.CopyToAsync(output, token);
            // The bundled database passed a full SQLite check before packaging.
            if (!await IsValidDatabaseAsync(partial, package, token, checkAllPages: false))
                throw new InvalidDataException("Bundled dictionary failed SQLite validation.");
            File.Move(partial, database, overwrite: true);
            return database;
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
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
