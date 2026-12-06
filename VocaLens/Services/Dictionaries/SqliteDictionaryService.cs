using Microsoft.Data.Sqlite;
using System.Text.Json;
using VocaLens.Models;
using VocaLens.Services.Packages;

namespace VocaLens.Services.Dictionaries;

internal sealed class SqliteDictionaryService : IDictionaryService
{
    internal static readonly SqliteDictionaryService Default = new();
    private readonly SemaphoreSlim initializationLock = new(1, 1);
    public async Task<IReadOnlyList<DictionaryEntry>> LookupAsync(DictionaryQuery query,
        CancellationToken cancellationToken = default)
    {
        string root = Path.Combine(FileSystem.AppDataDirectory, "packages", "dictionaries");
        var bundled = LanguageRegistry.Default.Find(query.SourceLanguage)?.Packages.FirstOrDefault(package =>
            package.Type == ResourcePackageType.Dictionary && package.Bundled && package.TargetLanguage == query.TargetLanguage);
        if (bundled != null) await EnsureBundledAsync(bundled, cancellationToken);
        if (!Directory.Exists(root)) return [];
        var currentPaths = LanguageRegistry.Default.All.SelectMany(language => language.Packages)
            .Where(package => package.Type == ResourcePackageType.Dictionary)
            .ToDictionary(package => package.Id, package =>
                Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!, "dictionary.db"),
                StringComparer.OrdinalIgnoreCase);
        var matches = new List<DictionaryEntry>();
        foreach (string database in Directory.EnumerateFiles(root, "dictionary.db", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string packageId = Path.GetRelativePath(root, database).Split(Path.DirectorySeparatorChar)[0];
            if (currentPaths.TryGetValue(packageId, out var currentPath) &&
                !database.Equals(currentPath, StringComparison.OrdinalIgnoreCase))
                continue;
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

    internal async Task<IReadOnlyList<DictionaryLookupMatch>> LookupHeadwordsAsync(IEnumerable<string> texts,
        string sourceLanguage, string targetLanguage, CancellationToken cancellationToken = default)
    {
        string[] candidates = texts.Where(text => !string.IsNullOrWhiteSpace(text))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (candidates.Length == 0) return [];

        string root = Path.Combine(FileSystem.AppDataDirectory, "packages", "dictionaries");
        var bundled = LanguageRegistry.Default.Find(sourceLanguage)?.Packages.FirstOrDefault(package =>
            package.Type == ResourcePackageType.Dictionary && package.Bundled && package.TargetLanguage == targetLanguage);
        if (bundled != null) await EnsureBundledAsync(bundled, cancellationToken);
        if (!Directory.Exists(root)) return [];
        var currentPaths = LanguageRegistry.Default.All.SelectMany(language => language.Packages)
            .Where(package => package.Type == ResourcePackageType.Dictionary)
            .ToDictionary(package => package.Id, package =>
                Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!, "dictionary.db"),
                StringComparer.OrdinalIgnoreCase);
        var matches = new List<DictionaryLookupMatch>();
        foreach (string database in Directory.EnumerateFiles(root, "dictionary.db", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string packageId = Path.GetRelativePath(root, database).Split(Path.DirectorySeparatorChar)[0];
            if (currentPaths.TryGetValue(packageId, out var currentPath) &&
                !database.Equals(currentPath, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (!await SupportsAsync(database, sourceLanguage, targetLanguage, cancellationToken)) continue;
                matches.AddRange(await LookupHeadwordsInDatabaseAsync(database, candidates, sourceLanguage, cancellationToken));
            }
            catch (SqliteException)
            {
                // A broken optional dictionary must not prevent other installed dictionaries from working.
            }
        }
        return matches;
    }

    private static async Task<IReadOnlyList<DictionaryLookupMatch>> LookupHeadwordsInDatabaseAsync(string databasePath,
        IReadOnlyList<string> candidates, string sourceLanguage, CancellationToken token)
    {
        var result = new List<DictionaryLookupMatch>();
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(token);
        foreach (string[] batch in candidates.Chunk(350))
        {
            token.ThrowIfCancellationRequested();
            var values = batch.Select((_, index) => $"($input{index},$normalized{index})");
            string cte = string.Join(",", values);
            await using var command = connection.CreateCommand();
            command.CommandText = $"""
                WITH candidates(input,normalized) AS (VALUES {cte})
                SELECT c.input,e.headword,e.lemma,e.part_of_speech
                FROM candidates c JOIN entries e ON e.source_language=$language AND e.normalized_headword=c.normalized
                UNION
                SELECT c.input,e.headword,e.lemma,e.part_of_speech
                FROM candidates c JOIN forms f ON f.normalized_form=c.normalized
                    JOIN entries e ON e.id=f.entry_id AND e.source_language=$language
                """;
            command.Parameters.AddWithValue("$language", sourceLanguage);
            for (int index = 0; index < batch.Length; index++)
            {
                command.Parameters.AddWithValue($"$input{index}", batch[index]);
                command.Parameters.AddWithValue($"$normalized{index}", JsonlDictionaryImporter.Normalize(batch[index]));
            }
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                result.Add(new(reader.GetString(0), reader.GetString(1), Text(reader, 2), Text(reader, 3)));
        }
        return result;
    }

    internal static async Task<IReadOnlyList<DictionaryEntry>> LookupDatabaseAsync(string databasePath,
        DictionaryQuery query, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath)) return [];
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM metadata WHERE key='schemaVersion'";
        int version = int.TryParse(await command.ExecuteScalarAsync(cancellationToken) as string, out var schema) ? schema : 1;
        bool detailed = version >= 2;
        string detailsColumn = detailed ? "e.details" : "NULL";
        command.CommandText = $"""
            SELECT e.id,e.headword,e.lemma,e.part_of_speech,e.source_language,{detailsColumn}
            FROM entries e
            WHERE e.source_language=$language AND e.id IN (
                SELECT id FROM entries WHERE source_language=$language AND normalized_headword=$text
                UNION
                SELECT entry_id FROM forms WHERE normalized_form=$text)
            ORDER BY CASE WHEN e.headword=$written THEN 0
                WHEN EXISTS (SELECT 1 FROM forms exact WHERE exact.entry_id=e.id AND exact.form=$written) THEN 1
                WHEN e.normalized_headword=$text THEN 2 ELSE 3 END, e.id
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$language", query.SourceLanguage);
        command.Parameters.AddWithValue("$text", JsonlDictionaryImporter.Normalize(query.Text));
        command.Parameters.AddWithValue("$written", query.Text.Trim().Normalize());
        command.Parameters.AddWithValue("$limit", query.Limit);
        var rows = new List<(long Id, string Headword, string? Lemma, string? PartOfSpeech, string Language, string? Details)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), Text(reader, 5)));
        }
        await reader.CloseAsync();
        var entries = new List<DictionaryEntry>();
        foreach (var row in rows)
            entries.Add(new(row.Headword, row.Lemma, row.PartOfSpeech, row.Language,
                await ReadSensesAsync(connection, row.Id, query.TargetLanguage, version, cancellationToken),
                await ReadFormsAsync(connection, row.Id, detailed, cancellationToken),
                row.Details == null ? null : JsonSerializer.Deserialize<DictionaryEntryDetails>(row.Details)));
        return entries;
    }

    private static async Task<IReadOnlyList<DictionarySense>> ReadSensesAsync(SqliteConnection connection, long entryId,
        string targetLanguage, int version, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = version >= 2
            ? "SELECT id,definition,grammar,definition_language,translated_definition,tags,source_id FROM senses WHERE entry_id=$id ORDER BY position"
            : "SELECT id,definition,grammar,NULL,NULL,NULL,NULL FROM senses WHERE entry_id=$id ORDER BY position";
        command.Parameters.AddWithValue("$id", entryId);
        var rows = new List<(long Id, string? Definition, string? Grammar, string? Language,
            string? TranslatedDefinition, string[] Tags, string? SourceId)>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
            rows.Add((reader.GetInt64(0), Text(reader, 1), Text(reader, 2), Text(reader, 3),
                Text(reader, 4), Tags(Text(reader, 5)), Text(reader, 6)));
        await reader.CloseAsync();
        var result = new List<DictionarySense>();
        foreach (var row in rows)
        {
            string? translation = await ScalarAsync(connection,
                "SELECT text FROM translations WHERE sense_id=$id AND language=$language LIMIT 1", row.Id, targetLanguage, token);
            var examples = await ReadExamplesAsync(connection, row.Id, version, token);
            var synonyms = await ListAsync(connection, "SELECT text FROM relations WHERE sense_id=$id AND relation_type='synonym'", row.Id, token);
            var antonyms = await ListAsync(connection, "SELECT text FROM relations WHERE sense_id=$id AND relation_type='antonym'", row.Id, token);
            result.Add(new(row.Definition, translation, examples.Select(example => example.Text).ToArray(),
                synonyms, antonyms, row.Grammar, row.Language, row.TranslatedDefinition, examples, row.Tags, row.SourceId));
        }
        return result;
    }

    private static async Task<IReadOnlyList<DictionaryExample>> ReadExamplesAsync(SqliteConnection connection,
        long senseId, int version, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        string columns = version switch
        {
            >= 3 => "source_language,translated_language,reference",
            2 => "source_language,translated_language,NULL",
            _ => "NULL,NULL,NULL"
        };
        command.CommandText = $"SELECT source_text,translated_text,{columns} FROM examples WHERE sense_id=$id ORDER BY rowid";
        command.Parameters.AddWithValue("$id", senseId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var examples = new List<DictionaryExample>();
        while (await reader.ReadAsync(token))
            examples.Add(new(reader.GetString(0), Text(reader, 1), Text(reader, 2), Text(reader, 3), Text(reader, 4)));
        return examples;
    }

    private static async Task<IReadOnlyList<DictionaryForm>> ReadFormsAsync(SqliteConnection connection,
        long entryId, bool detailed, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = detailed
            ? "SELECT form,tags FROM forms WHERE entry_id=$id ORDER BY rowid"
            : "SELECT form,NULL FROM forms WHERE entry_id=$id ORDER BY rowid";
        command.Parameters.AddWithValue("$id", entryId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var forms = new List<DictionaryForm>();
        while (await reader.ReadAsync(token))
            forms.Add(new(reader.GetString(0), Tags(Text(reader, 1))));
        return forms;
    }

    private static string? Text(SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : reader.GetString(column);

    private static string[] Tags(string? json) =>
        json == null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

    private async Task EnsureBundledAsync(ResourcePackageDefinition package, CancellationToken token)
    {
        string database = Path.Combine(Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(package))!,
            "dictionary.db");
        if (File.Exists(database)) return;
        await initializationLock.WaitAsync(token);
        try
        {
            if (File.Exists(database)) return;
            await new DictionaryPackageInstaller().EnsureInstalledAsync(package, cancellationToken: token);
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
