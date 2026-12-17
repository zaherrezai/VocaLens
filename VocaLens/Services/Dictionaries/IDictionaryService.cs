using VocaLens.Models;

namespace VocaLens.Services.Dictionaries;

/// <summary>Looks words up in the installed offline dictionaries.</summary>
internal interface IDictionaryService
{
    /// <summary>Finds full entries (meanings, forms, examples) for one word.</summary>
    Task<IReadOnlyList<DictionaryEntry>> LookupAsync(DictionaryQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>Checks many texts at once and returns the ones that are dictionary headwords. Used to find phrases in a scan.</summary>
    Task<IReadOnlyList<DictionaryLookupMatch>> LookupHeadwordsAsync(IEnumerable<string> texts,
        string sourceLanguage, string targetLanguage, CancellationToken cancellationToken = default,
        bool installBundled = true);
}

/// <summary>Builds a dictionary database from a JSON-lines export (Kaikki format).</summary>
internal interface IDictionaryInstaller
{
    Task ImportJsonLinesAsync(Stream jsonLines, string databasePath, string sourceLanguage,
        string targetLanguage, IProgress<long>? progress = null, CancellationToken cancellationToken = default);
}
