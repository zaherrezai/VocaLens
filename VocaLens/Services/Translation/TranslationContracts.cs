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
    string Name { get; }
    string ModelName(string model);
    Task<bool> IsAvailableAsync(LanguagePair pair, CancellationToken cancellationToken = default);
    string[] RequiredModels(LanguagePair pair);
    Task<bool> IsInstalledAsync(string model);
    Task DownloadAsync(string model);
    Task RemoveAsync(string model);
}

internal static class OfflineTranslation
{
    internal static IReadOnlyList<IOfflineModelProvider> Providers { get; } =
#if ANDROID
        OperatingSystem.IsAndroidVersionAtLeast(23) ? [AndroidOfflineTranslator.Instance] : [];
#else
        [];
#endif

    internal static IOfflineModelProvider? Preferred(LanguagePair pair) => Providers.FirstOrDefault(
        provider => provider.Id == Preferences.Default.Get(Key(pair), "") && provider.Supports(pair));

    internal static void SetPreferred(LanguagePair pair, IOfflineModelProvider? provider) =>
        Preferences.Default.Set(Key(pair), provider?.Id ?? "");

    private static string Key(LanguagePair pair) => $"translation.offline.{pair.SourceLanguage}.{pair.TargetLanguage}";
}
