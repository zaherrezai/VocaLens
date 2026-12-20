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

/// <summary>
/// A local AI model that can translate several texts with one call. This is much faster than one call per text,
/// because the model reads its instructions only once.
/// </summary>
internal interface ILocalBatchTranslator
{
    /// <summary>
    /// Translates all texts with one model call. Returns one translation per text, in the same order,
    /// or null when the model answer could not be read (then the caller translates the texts one by one).
    /// </summary>
    Task<string?[]?> TranslateManyAsync(string[] texts, LanguagePair pair, CancellationToken token);
}

/// <summary>A local model that can also write a definition and examples.</summary>
internal interface ILocalCardDetailsProvider
{
    Task<LocalCardDetails?> GenerateDetailsAsync(LocalCardDetailsRequest request, CancellationToken token);
}

/// <summary>Request for a definition and examples from a local model.</summary>
/// <param name="NeedsTranslation">True when the card has no meaning yet. Only the on-device model uses it.</param>
internal sealed record LocalCardDetailsRequest(LanguagePair Pair, string Text, bool IsPhrase, string Context,
    string? Definition, bool NeedsExamples, bool NeedsTranslation = false);
/// <summary>
/// Definition and examples from a local model. The on-device model also fills the meaning (Translation),
/// the part of speech and, for nouns, the article and plural. Ollama leaves these empty.
/// </summary>
internal sealed record LocalCardDetails(string? Definition, LocalCardExample[]? Examples, string? Translation = null,
    string? PartOfSpeech = null, string? Article = null, string? Plural = null);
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
    /// <summary>Downloads a model. Progress (0 to 1) is reported when the provider knows it.</summary>
    Task DownloadAsync(string model, IProgress<double>? progress);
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

    /// <summary>Collects the offline translators of this platform.</summary>
    /// <param name="preferences">Where the chosen translator is saved.</param>
    /// <param name="localModels">The on-device AI models. Only offered on iPhone for now, where llama.cpp is included.</param>
    public OfflineTranslation(IPreferences preferences, VocaLens.Services.LocalAi.ILocalModelTranslators localModels)
    {
        this.preferences = preferences;
        var providers = new List<IOfflineModelProvider>();
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(23)) providers.Add(new AndroidOfflineTranslator());
#elif IOS
        if (OperatingSystem.IsIOSVersionAtLeast(18)) providers.Add(new IosOfflineTranslator());
        if (VocaLens.Services.LocalAi.LlamaNative.IsIncluded) providers.AddRange(localModels.All);
#endif
        Providers = providers;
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
