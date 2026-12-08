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

internal interface ILocalTranslator : ITranslationProvider
{
    Task<bool> IsAvailableAsync(LanguagePair pair, CancellationToken cancellationToken = default);
}

internal interface ILocalCardDetailsProvider
{
    Task<LocalCardDetails?> GenerateDetailsAsync(LocalCardDetailsRequest request, CancellationToken token);
}

internal sealed record LocalCardDetailsRequest(LanguagePair Pair, string Text, bool IsPhrase, string Context,
    string? Definition, bool NeedsExamples);
internal sealed record LocalCardDetails(string? Definition, LocalCardExample[]? Examples);
internal sealed record LocalCardExample(string? Text, string? Translation);

internal interface IOfflineModelProvider : ILocalTranslator
{
    string Name { get; }
    string Profile { get; }
    string ModelName(string model);
    string[] RequiredModels(LanguagePair pair);
    Task<bool> IsInstalledAsync(string model);
    Task DownloadAsync(string model);
    Task RemoveAsync(string model);
}

internal static class OfflineTranslation
{
    internal static ILocalTranslator? ForCards(LanguagePair pair)
    {
#if WINDOWS
        if (OllamaTranslator.SelectedModel is { Length: > 0 } model)
            return new OllamaTranslator(model);
#endif
        return Preferred(pair);
    }

internal static IReadOnlyList<IOfflineModelProvider> Providers { get; } =
#if ANDROID
    OperatingSystem.IsAndroidVersionAtLeast(23)
        ? [AndroidOfflineTranslator.Instance] : [];
#elif IOS
    OperatingSystem.IsIOSVersionAtLeast(18)
        ? [IosOfflineTranslator.Instance] : [];
#else
    [];
#endif

    internal static IOfflineModelProvider? Preferred(LanguagePair pair)
    {
        string selected = Preferences.Default.Get(Key(pair), "");
        return Providers.FirstOrDefault(provider => provider.Supports(pair) &&
            (selected.Length == 0 || provider.Id == selected));
    }

    internal static void SetPreferred(LanguagePair pair, IOfflineModelProvider? provider) =>
        Preferences.Default.Set(Key(pair), provider?.Id ?? "off");

    private static string Key(LanguagePair pair) => $"translation.offline.{pair.SourceLanguage}.{pair.TargetLanguage}";
}
