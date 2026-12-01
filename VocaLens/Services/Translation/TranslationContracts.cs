namespace VocaLens.Services.Translation;

internal sealed record LanguagePair(string SourceLanguage, string TargetLanguage);
internal sealed record TranslationRequest(string Text, LanguagePair Pair, string? Context = null);
internal sealed record TranslationResult(string Text, string ProviderId, bool Offline);

internal interface ITranslationProvider
{
    string Id { get; }
    bool Supports(LanguagePair pair);
    Task<TranslationResult> TranslateAsync(TranslationRequest request,
        CancellationToken cancellationToken = default);
}

internal interface IOfflineModelProvider : ITranslationProvider
{
    string PackageId { get; }
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);
}
