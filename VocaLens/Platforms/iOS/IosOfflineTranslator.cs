using MLKitTranslate;

namespace VocaLens.Services.Translation;

/// <summary>
/// Offline translation on iPhone with Google ML Kit. Each language needs a model of about 30 MB,
/// which is downloaded once in Settings. English is built in.
/// </summary>
internal sealed class IosOfflineTranslator : IOfflineModelProvider
{
    // How long a model download may take before it counts as failed.
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);
    // How long one translation may take.
    private static readonly TimeSpan TranslateTimeout = TimeSpan.FromSeconds(30);

    // Language codes that ML Kit can translate (see the ML Kit translation language list).
    private static readonly HashSet<string> SupportedLanguages = new(
        ("af sq ar be bn bg ca zh hr cs da nl en eo et fi fr gl ka de " +
         "el gu ht he hi hu is id ga it ja kn ko lv lt mk ms mt mr " +
         "no fa pl pt ro ru sk sl es sw sv tl ta te th tr uk ur vi cy")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    private static MLKModelManager Models => MLKModelManager.ModelManager();

    /// <inheritdoc/>
    public string Id => "mlkit-translate";

    /// <inheritdoc/>
    public string Name => "Google ML Kit";

    /// <inheritdoc/>
    public string Profile => "Compact multilingual";

    /// <inheritdoc/>
    public string ModelName(string model) =>
        LanguageRegistry.Default.Find(model)?.Name ?? model;

    /// <inheritdoc/>
    public bool Supports(LanguagePair pair) =>
        pair.SourceLanguage != pair.TargetLanguage &&
        SupportedLanguages.Contains(pair.SourceLanguage) &&
        SupportedLanguages.Contains(pair.TargetLanguage);

    /// <inheritdoc/>
    public string[] RequiredModels(LanguagePair pair)
    {
        if (!Supports(pair)) return [];
        var models = new List<string>();
        foreach (string code in new[] { pair.SourceLanguage, pair.TargetLanguage })
        {
            if (code != "en" && !models.Contains(code)) models.Add(code);
        }
        return models.ToArray();
    }

    /// <inheritdoc/>
    public Task<bool> IsInstalledAsync(string model)
    {
        if (model == "en") return Task.FromResult(true);
        if (!SupportedLanguages.Contains(model)) return Task.FromResult(false);

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            using var remote = MLKTranslateRemoteModel.TranslateRemoteModelWithLanguage(model);
            return Models.IsModelDownloaded(remote);
        });
    }

    /// <inheritdoc/>
    public async Task<bool> IsAvailableAsync(LanguagePair pair, CancellationToken cancellationToken = default)
    {
        if (!Supports(pair)) return false;
        foreach (string model in RequiredModels(pair))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await IsInstalledAsync(model)) return false;
        }
        return true;
    }

    /// <summary>
    /// Downloads one language model. Works on Wi-Fi and mobile data (like on Android).
    /// Progress is reported from 0 to 1 while the download runs.
    /// </summary>
    public async Task DownloadAsync(string model, IProgress<double>? progress)
    {
        if (!SupportedLanguages.Contains(model)) throw new NotSupportedException(model);
        if (await IsInstalledAsync(model)) return;

        using var remote = MLKTranslateRemoteModel.TranslateRemoteModelWithLanguage(model);
        using var conditions = new MLKModelDownloadConditions(true, true);
        using var download = await MainThread.InvokeOnMainThreadAsync(() => Models.DownloadModel(remote, conditions));

        // ML Kit has no "finished" callback here, so check twice a second whether the model is there.
        using var timeout = new CancellationTokenSource(DownloadTimeout);
        try
        {
            while (!await IsInstalledAsync(model))
            {
                progress?.Report(download.FractionCompleted);
                await Task.Delay(500, timeout.Token);
            }
            progress?.Report(1);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Download did not complete: {model}");
        }
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(string model)
    {
        if (model == "en" || !await IsInstalledAsync(model)) return;

        using var remote = MLKTranslateRemoteModel.TranslateRemoteModelWithLanguage(model);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            Models.DeleteDownloadedModel(remote, error =>
            {
                if (error != null)
                    completion.TrySetException(new InvalidOperationException(error.LocalizedDescription));
                else
                    completion.TrySetResult(true);
            });
        });
        await completion.Task;
    }

    /// <inheritdoc/>
    public async Task<TranslationResult> TranslateAsync(TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await IsAvailableAsync(request.Pair, cancellationToken))
            throw new InvalidOperationException("The selected translation models are not installed.");

        using var options = new MLKTranslatorOptions(request.Pair.SourceLanguage, request.Pair.TargetLanguage);
        using var translator = MLKTranslator.TranslatorWithOptions(options);

        await PrepareTranslatorAsync(translator, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            translator.TranslateText(request.Text, (result, error) =>
            {
                if (error != null)
                    completion.TrySetException(new InvalidOperationException(error.LocalizedDescription));
                else if (result == null)
                    completion.TrySetException(new InvalidOperationException("Translation returned no result."));
                else
                    completion.TrySetResult(result);
            });
        });

        string translated = await completion.Task.WaitAsync(TranslateTimeout, cancellationToken);
        return new TranslationResult(translated, Id, true);
    }

    /// <summary>Lets ML Kit load the installed models into the translator before the first translation.</summary>
    private static async Task PrepareTranslatorAsync(MLKTranslator translator, CancellationToken cancellationToken)
    {
        var preparation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            translator.DownloadModelIfNeededWithCompletion(error =>
            {
                if (error != null)
                    preparation.TrySetException(new InvalidOperationException(error.LocalizedDescription));
                else
                    preparation.TrySetResult(true);
            });
        });
        await preparation.Task.WaitAsync(TranslateTimeout, cancellationToken);
    }
}
