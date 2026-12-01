using Microsoft.Data.Sqlite;
using VocaLens.Models;
using VocaLens.Services.Packages;

namespace VocaLens.Services.Dictionaries;

internal sealed class SqliteDictionaryService : IDictionaryService
{
    internal static readonly SqliteDictionaryService Default = new();
    private readonly SemaphoreSlim initializationLock = new(1, 1);
    private static ResourcePackageDefinition SamplePackage => LanguageRegistry.Default.Find("de")!.Packages
        .First(x => x.Type == ResourcePackageType.Dictionary && x.TargetLanguage == "fa");

    public async Task<IReadOnlyList<DictionaryEntry>> LookupAsync(DictionaryQuery query,
        CancellationToken cancellationToken = default)
    {
        await EnsureSampleAsync(cancellationToken);
        string root = Path.Combine(FileSystem.AppDataDirectory, "packages", "dictionaries");
        var matches = new List<DictionaryEntry>();
        foreach (string database in Directory.EnumerateFiles(root, "dictionary.db", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!await SupportsAsync(database, query.SourceLanguage, query.TargetLanguage, cancellationToken)) continue;
                matches.AddRange(await LookupDatabaseAsync(database, query, cancellationToken));
                if (matches.Count >= query.Limit) break;
            }
            catch (SqliteException)
            {
                // A broken optional dictionary must not prevent other installed dictionaries from working.
            }
        }
        return matches.Take(query.Limit).ToArray();
    }

    internal static async Task<IReadOnlyList<DictionaryEntry>> LookupDatabaseAsync(string databasePath,
        DictionaryQuery query, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath)) return [];
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT e.id,e.headword,e.lemma,e.part_of_speech,e.source_language
            FROM entries e LEFT JOIN forms f ON f.entry_id=e.id
            WHERE e.source_language=$language AND (e.normalized_headword=$text OR f.normalized_form=$text)
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$language", query.SourceLanguage);
        command.Parameters.AddWithValue("$text", JsonlDictionaryImporter.Normalize(query.Text));
        command.Parameters.AddWithValue("$limit", query.Limit);
        var rows = new List<(long Id, string Headword, string? Lemma, string? PartOfSpeech, string Language)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4)));
        }
        await reader.CloseAsync();
        var entries = new List<DictionaryEntry>();
        foreach (var row in rows)
            entries.Add(new(row.Headword, row.Lemma, row.PartOfSpeech, row.Language,
                await ReadSensesAsync(connection, row.Id, query.TargetLanguage, cancellationToken)));
        return entries;
    }

    private static async Task<IReadOnlyList<DictionarySense>> ReadSensesAsync(SqliteConnection connection, long entryId,
        string targetLanguage, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,definition,grammar FROM senses WHERE entry_id=$id ORDER BY position";
        command.Parameters.AddWithValue("$id", entryId);
        var rows = new List<(long Id, string? Definition, string? Grammar)>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
            rows.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        await reader.CloseAsync();
        var result = new List<DictionarySense>();
        foreach (var row in rows)
        {
            string? translation = await ScalarAsync(connection,
                "SELECT text FROM translations WHERE sense_id=$id AND language=$language LIMIT 1", row.Id, targetLanguage, token);
            var examples = await ListAsync(connection, "SELECT source_text FROM examples WHERE sense_id=$id", row.Id, token);
            var synonyms = await ListAsync(connection, "SELECT text FROM relations WHERE sense_id=$id AND relation_type='synonym'", row.Id, token);
            var antonyms = await ListAsync(connection, "SELECT text FROM relations WHERE sense_id=$id AND relation_type='antonym'", row.Id, token);
            result.Add(new(row.Definition, translation, examples, synonyms, antonyms, row.Grammar));
        }
        return result;
    }

    private async Task EnsureSampleAsync(CancellationToken token)
    {
        string database = Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(SamplePackage))!,
            "dictionary.db");
        if (File.Exists(database)) return;
        await initializationLock.WaitAsync(token);
        try
        {
            if (File.Exists(database)) return;
            await new DictionaryPackageInstaller().EnsureInstalledAsync(SamplePackage, cancellationToken: token);
        }
        finally { initializationLock.Release(); }
    }

    private static async Task<bool> SupportsAsync(string databasePath, string sourceLanguage, string targetLanguage,
        CancellationToken token)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT key,value FROM metadata WHERE key IN ('sourceLanguage','targetLanguage')";
        string? source = null;
        string? target = null;
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            if (reader.GetString(0) == "sourceLanguage") source = reader.GetString(1);
            else target = reader.GetString(1);
        }
        return source == sourceLanguage && target == targetLanguage;
    }

    private static async Task<string?> ScalarAsync(SqliteConnection connection, string sql, long id, string language,
        CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$language", language);
        return await command.ExecuteScalarAsync(token) as string;
    }

    private static async Task<IReadOnlyList<string>> ListAsync(SqliteConnection connection, string sql, long id,
        CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) values.Add(reader.GetString(0));
        return values;
    }
}
