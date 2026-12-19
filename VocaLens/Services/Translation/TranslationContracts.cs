namespace VocaLens.Services.Translation;

/// <summary>Source language and translation language, for example de → fa.</summary>
internal sealed record LanguagePair(string SourceLanguage, string TargetLanguage);
/// <summary>Text to translate, with optional context.</summary>
internal sealed record TranslationRequest(string Text, LanguagePair Pair, string? Context = null);
/// <summary>A translation and which provider made it.</summary>
internal sealed record TranslationResult(string Text, string ProviderId, bool Offline);

/// <summary>Something that can translate text.</summary>
internal interface ITranslationProvider
{
    string Id { get; }
    bool Supports(LanguagePair pair);
    Task<TranslationResult> TranslateAsync(TranslationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>A translator that runs on the device or on the local network.</summary>
internal interface ILocalTranslator : ITranslationProvider
{
    Task<bool> IsAvailableAsync(LanguagePair pair, CancellationToken cancellationToken = default);
}

/// <summary>A local model that can also write a definition and examples.</summary>
internal interface ILocalCardDetailsProvider
{
    Task<LocalCardDetails?> GenerateDetailsAsync(LocalCardDetailsRequest request, CancellationToken token);
}

/// <summary>Request for a definition and examples from a local model.</summary>
internal sealed record LocalCardDetailsRequest(LanguagePair Pair, string Text, bool IsPhrase, string Context,
    string? Definition, bool NeedsExamples);
/// <summary>Definition and examples from a local model.</summary>
internal sealed record LocalCardDetails(string? Definition, LocalCardExample[]? Examples);
/// <summary>One example sentence from a local model.</summary>
internal sealed record LocalCardExample(string? Text, string? Translation);

/// <summary>A local translator whose models can be downloaded and removed.</summary>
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

/// <summary>Chooses the local translator for a language pair (ML Kit or Ollama).</summary>
internal interface IOfflineTranslation
{
    /// <summary>The offline model providers of this platform.</summary>
    IReadOnlyList<IOfflineModelProvider> Providers { get; }

    /// <summary>The local translator to use for cards in this language pair, or null.</summary>
    ILocalTranslator? ForCards(LanguagePair pair);

    /// <summary>The offline model provider the user chose for this language pair.</summary>
    IOfflineModelProvider? Preferred(LanguagePair pair);

    /// <summary>Saves the offline model provider for this language pair.</summary>
    void SetPreferred(LanguagePair pair, IOfflineModelProvider? provider);
}

/// <summary>Chooses the local translator for a language pair and keeps the choice in the app preferences.</summary>
internal sealed class OfflineTranslation : IOfflineTranslation
{
    private readonly IPreferences preferences;

    public OfflineTranslation(IPreferences preferences)
    {
        this.preferences = preferences;
#if ANDROID
        Providers = OperatingSystem.IsAndroidVersionAtLeast(23) ? [AndroidOfflineTranslator.Instance] : [];
#elif IOS
        Providers = OperatingSystem.IsIOSVersionAtLeast(18) ? [IosOfflineTranslator.Instance] : [];
#else
        Providers = [];
#endif
    }

    /// <inheritdoc/>
    public IReadOnlyList<IOfflineModelProvider> Providers { get; }

    /// <inheritdoc/>
    public ILocalTranslator? ForCards(LanguagePair pair)
    {
#if WINDOWS
        if (OllamaTranslator.SelectedModel is { Length: > 0 } model)
            return new OllamaTranslator(model);
#endif
        return Preferred(pair);
    }

    /// <inheritdoc/>
    public IOfflineModelProvider? Preferred(LanguagePair pair)
    {
        string selected = preferences.Get(Key(pair), "");
        foreach (var provider in Providers)
        {
            if (provider.Supports(pair) && (selected.Length == 0 || provider.Id == selected))
                return provider;
        }
        return null;
    }

    /// <inheritdoc/>
    public void SetPreferred(LanguagePair pair, IOfflineModelProvider? provider) =>
        preferences.Set(Key(pair), provider?.Id ?? "off");

    private static string Key(LanguagePair pair) => $"translation.offline.{pair.SourceLanguage}.{pair.TargetLanguage}";
}
