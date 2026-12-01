using VocaLens.Models;

namespace VocaLens.Services.Dictionaries;

internal interface IDictionaryService
{
    Task<IReadOnlyList<DictionaryEntry>> LookupAsync(DictionaryQuery query,
        CancellationToken cancellationToken = default);
}

internal interface IDictionaryInstaller
{
    Task ImportJsonLinesAsync(Stream jsonLines, string databasePath, string sourceLanguage,
        string targetLanguage, IProgress<long>? progress = null, CancellationToken cancellationToken = default);
}
