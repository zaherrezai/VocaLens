using System.Text.Json;
using Microsoft.Data.Sqlite;
using VocaLens.Models;

namespace VocaLens.Services.Dictionaries;

/// <summary>Imports a Kaikki JSON-lines dictionary export into a SQLite database.</summary>
internal sealed class JsonlDictionaryImporter : IDictionaryInstaller
{
    /// <inheritdoc/>
    public async Task ImportJsonLinesAsync(Stream jsonLines, string databasePath, string sourceLanguage,
        string targetLanguage, IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        string partial = databasePath + ".partial";
        if (File.Exists(partial)) File.Delete(partial);
        try
        {
            await using var connection = new SqliteConnection($"Data Source={partial};Pooling=False");
            await connection.OpenAsync(cancellationToken);
            await CreateSchemaAsync(connection, cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await ExecuteAsync(connection, transaction, "INSERT INTO metadata(key,value) VALUES('sourceLanguage',$value)",
                cancellationToken, ("$value", sourceLanguage));
            await ExecuteAsync(connection, transaction, "INSERT INTO metadata(key,value) VALUES('targetLanguage',$value)",
                cancellationToken, ("$value", targetLanguage));
            await ExecuteAsync(connection, transaction, "INSERT INTO metadata(key,value) VALUES('schemaVersion','3')",
                cancellationToken);
            using var reader = new StreamReader(jsonLines, leaveOpen: true);
            long count = 0;
            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                using JsonDocument document = JsonDocument.Parse(line);
                await InsertEntryAsync(connection, transaction, document.RootElement, sourceLanguage, targetLanguage,
                    cancellationToken);
                count++;
                if (count % 100 == 0) progress?.Report(count);
            }
            await transaction.CommitAsync(cancellationToken);
            await connection.CloseAsync();
            File.Move(partial, databasePath, true);
            progress?.Report(count);
        }
        catch
        {
            try { File.Delete(partial); }
            catch (IOException) { }
            throw;
        }
    }

    private static async Task CreateSchemaAsync(SqliteConnection connection, CancellationToken token)
    {
        const string sql = """
            PRAGMA journal_mode=DELETE;
            CREATE TABLE metadata(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE entries(
                id INTEGER PRIMARY KEY,
                headword TEXT NOT NULL,
                normalized_headword TEXT NOT NULL,
                lemma TEXT,
                part_of_speech TEXT,
                source_language TEXT NOT NULL,
                details TEXT);
            CREATE INDEX ix_entries_lookup ON entries(source_language, normalized_headword);
            CREATE TABLE forms(entry_id INTEGER NOT NULL, form TEXT NOT NULL, normalized_form TEXT NOT NULL, tags TEXT,
                FOREIGN KEY(entry_id) REFERENCES entries(id));
            CREATE INDEX ix_forms_lookup ON forms(normalized_form);
            CREATE TABLE senses(
                id INTEGER PRIMARY KEY,
                entry_id INTEGER NOT NULL,
                position INTEGER NOT NULL,
                definition TEXT,
                grammar TEXT,
                definition_language TEXT,
                translated_definition TEXT,
                tags TEXT,
                source_id TEXT,
                FOREIGN KEY(entry_id) REFERENCES entries(id));
            CREATE TABLE translations(sense_id INTEGER NOT NULL, language TEXT NOT NULL, text TEXT NOT NULL,
                FOREIGN KEY(sense_id) REFERENCES senses(id));
            CREATE TABLE examples(sense_id INTEGER NOT NULL, source_text TEXT NOT NULL, translated_text TEXT,
                source_language TEXT, translated_language TEXT, reference TEXT,
                FOREIGN KEY(sense_id) REFERENCES senses(id));
            CREATE TABLE relations(sense_id INTEGER NOT NULL, relation_type TEXT NOT NULL, text TEXT NOT NULL,
                FOREIGN KEY(sense_id) REFERENCES senses(id));
            CREATE INDEX ix_forms_entry ON forms(entry_id);
            CREATE INDEX ix_senses_entry ON senses(entry_id,position);
            CREATE INDEX ix_translations_sense ON translations(sense_id,language);
            CREATE INDEX ix_examples_sense ON examples(sense_id);
            CREATE INDEX ix_relations_sense ON relations(sense_id,relation_type);
            """;
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task InsertEntryAsync(SqliteConnection connection, System.Data.Common.DbTransaction transaction,
        JsonElement entry, string sourceLanguage, string targetLanguage, CancellationToken token)
    {
        string headword = Text(entry, "headword") ?? Text(entry, "word") ?? throw new InvalidDataException("Dictionary entry has no headword.");
        string? lemma = Text(entry, "lemma");
        string? pos = Text(entry, "partOfSpeech") ?? Text(entry, "pos");
        var details = new DictionaryEntryDetails(FirstText(entry, "sounds", "ipa"),
            Text(entry, "hyphenation") ?? ReadHyphenation(entry), Text(entry, "etymology_text"),
            Words(entry, "synonyms"), Words(entry, "antonyms"),
            Words(entry, "related").Concat(Words(entry, "coordinate_terms")).Concat(Words(entry, "hypernyms"))
                .Concat(Words(entry, "hyponyms")).Concat(Words(entry, "holonyms")).Concat(Words(entry, "meronyms"))
                .Distinct(StringComparer.Ordinal).ToArray(),
            Words(entry, "derived"), Text(entry, "sourceUrl"));
        long entryId = await InsertAsync(connection, transaction,
            "INSERT INTO entries(headword,normalized_headword,lemma,part_of_speech,source_language,details) VALUES($h,$n,$l,$p,$s,$d); SELECT last_insert_rowid();",
            token, ("$h", headword), ("$n", Normalize(headword)), ("$l", lemma), ("$p", pos), ("$s", sourceLanguage),
            ("$d", JsonSerializer.Serialize(details)));

        if (entry.TryGetProperty("forms", out JsonElement forms) && forms.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement form in forms.EnumerateArray())
            {
                string? value = form.ValueKind == JsonValueKind.String ? form.GetString() : Text(form, "form");
                if (!string.IsNullOrWhiteSpace(value))
                    await ExecuteAsync(connection, transaction,
                        "INSERT INTO forms(entry_id,form,normalized_form,tags) VALUES($id,$f,$n,$tags)", token,
                        ("$id", entryId), ("$f", value), ("$n", Normalize(value)), ("$tags", ReadTags(form)));
            }
        }

        if (!entry.TryGetProperty("senses", out JsonElement senses) || senses.ValueKind != JsonValueKind.Array) return;
        int position = 0;
        foreach (JsonElement sense in senses.EnumerateArray())
        {
            string? definition = Text(sense, "definition") ?? FirstString(sense, "glosses");
            string? grammar = Text(sense, "grammar");
            long senseId = await InsertAsync(connection, transaction,
                """
                INSERT INTO senses(entry_id,position,definition,grammar,definition_language,translated_definition,tags,source_id)
                VALUES($e,$p,$d,$g,$l,$t,$tags,$id); SELECT last_insert_rowid();
                """,
                token, ("$e", entryId), ("$p", position++), ("$d", definition), ("$g", grammar),
                ("$l", Text(sense, "definitionLanguage") ?? Text(entry, "definitionLanguage") ??
                    (Text(sense, "definition") != null ? sourceLanguage : null)),
                ("$t", Text(sense, "translatedDefinition")), ("$tags", ReadTags(sense)), ("$id", Text(sense, "id")));

            foreach (string translation in ReadTranslations(sense, targetLanguage))
                await ExecuteAsync(connection, transaction,
                    "INSERT INTO translations(sense_id,language,text) VALUES($s,$l,$t)", token,
                    ("$s", senseId), ("$l", targetLanguage), ("$t", translation));
            if (sense.TryGetProperty("examples", out JsonElement examples) && examples.ValueKind == JsonValueKind.Array)
                foreach (JsonElement example in examples.EnumerateArray())
                {
                    string? exampleText = example.ValueKind == JsonValueKind.String ? example.GetString() : Text(example, "text");
                    if (string.IsNullOrWhiteSpace(exampleText)) continue;
                    string? english = Text(example, "english");
                    await ExecuteAsync(connection, transaction,
                        """
                        INSERT INTO examples(sense_id,source_text,translated_text,source_language,translated_language,reference)
                        VALUES($s,$t,$x,$l,$xl,$ref)
                        """, token, ("$s", senseId), ("$t", exampleText),
                        ("$x", Text(example, "translatedText") ?? Text(example, "translation") ?? english),
                        ("$l", Text(example, "language") ?? sourceLanguage),
                        ("$xl", Text(example, "translationLanguage") ?? (english == null ? targetLanguage : "en")),
                        ("$ref", Text(example, "ref")));
                }
            await InsertRelationsAsync(connection, transaction, senseId, entry, sense, senses.GetArrayLength(),
                "synonyms", "synonym", token);
            await InsertRelationsAsync(connection, transaction, senseId, entry, sense, senses.GetArrayLength(),
                "antonyms", "antonym", token);
        }
    }

    private static async Task InsertRelationsAsync(SqliteConnection connection,
        System.Data.Common.DbTransaction transaction, long senseId, JsonElement entry, JsonElement sense,
        int senseCount, string property, string relation, CancellationToken token)
    {
        var terms = ReadStrings(sense, property, "word");
        if (senseCount == 1) terms = terms.Concat(ReadStrings(entry, property, "word"));
        foreach (string word in terms.Distinct(StringComparer.Ordinal))
            await ExecuteAsync(connection, transaction,
                "INSERT INTO relations(sense_id,relation_type,text) VALUES($s,$r,$t)", token,
                ("$s", senseId), ("$r", relation), ("$t", word));
    }

    private static string? ReadTags(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("tags", out var tags) &&
        tags.ValueKind == JsonValueKind.Array ? tags.GetRawText() : null;

    private static string[] Words(JsonElement item, string property) =>
        ReadStrings(item, property, "word").Distinct(StringComparer.Ordinal).ToArray();

    private static string? FirstText(JsonElement item, string array, string property) =>
        ReadStrings(item, array, property).FirstOrDefault();

    private static string? ReadHyphenation(JsonElement entry)
    {
        if (!entry.TryGetProperty("hyphenations", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String) return item.GetString();
            var parts = ReadStrings(item, "parts").ToArray();
            if (parts.Length > 0) return string.Join("·", parts);
        }
        return null;
    }

    private static IEnumerable<string> ReadTranslations(JsonElement sense, string targetLanguage)
    {
        if (sense.TryGetProperty("translations", out JsonElement translations))
        {
            if (translations.ValueKind == JsonValueKind.Object && translations.TryGetProperty(targetLanguage, out JsonElement target))
                foreach (string value in ReadArray(target)) yield return value;
            else if (translations.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in translations.EnumerateArray())
                    if (Text(item, "lang_code") == targetLanguage || Text(item, "language") == targetLanguage)
                    {
                        string? value = Text(item, "word") ?? Text(item, "text");
                        if (!string.IsNullOrWhiteSpace(value)) yield return value;
                    }
        }
        foreach (string value in ReadStrings(sense, "glosses_" + targetLanguage)) yield return value;
    }

    private static IEnumerable<string> ReadStrings(JsonElement parent, string property, string? objectProperty = null)
    {
        if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array) yield break;
        foreach (JsonElement item in value.EnumerateArray())
        {
            string? text = item.ValueKind == JsonValueKind.String ? item.GetString() : objectProperty == null ? null : Text(item, objectProperty);
            if (!string.IsNullOrWhiteSpace(text)) yield return text;
        }
    }

    private static IEnumerable<string> ReadArray(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? new[] { value.GetString()! } :
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!) : Enumerable.Empty<string>();

    private static string? FirstString(JsonElement parent, string property) => ReadStrings(parent, property).FirstOrDefault();
    private static string? Text(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    /// <summary>Lower-cases and trims text for dictionary lookups.</summary>
    internal static string Normalize(string value) => value.Trim().Normalize().ToLowerInvariant();

    private static async Task<long> InsertAsync(SqliteConnection connection, System.Data.Common.DbTransaction transaction,
        string sql, CancellationToken token, params (string Name, object? Value)[] values)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = (SqliteTransaction)transaction;
        command.CommandText = sql;
        foreach (var value in values) command.Parameters.AddWithValue(value.Name, value.Value ?? DBNull.Value);
        return (long)(await command.ExecuteScalarAsync(token) ?? 0L);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, System.Data.Common.DbTransaction transaction,
        string sql, CancellationToken token, params (string Name, object? Value)[] values)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = (SqliteTransaction)transaction;
        command.CommandText = sql;
        foreach (var value in values) command.Parameters.AddWithValue(value.Name, value.Value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(token);
    }
}
