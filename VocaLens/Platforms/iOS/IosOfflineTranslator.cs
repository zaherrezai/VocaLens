using MLKitTranslate;

namespace VocaLens.Services.Translation;

internal sealed class IosOfflineTranslator : IOfflineModelProvider
{
    internal static readonly IosOfflineTranslator Instance = new();

    private static MLKModelManager Models =>
        MLKModelManager.ModelManager();

    private static readonly HashSet<string> SupportedLanguages = new(
        ("af sq ar be bn bg ca zh hr cs da nl en eo et fi fr gl ka de " +
         "el gu ht he hi hu is id ga it ja kn ko lv lt mk ms mt mr " +
         "no fa pl pt ro ru sk sl es sw sv tl ta te th tr uk ur vi cy")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    public string Id => "mlkit-translate";

    public string Name => "Google ML Kit";

    public string Profile => "Compact multilingual";

    public string ModelName(string model) =>
        LanguageRegistry.Default.Find(model)?.Name ?? model;

    public bool Supports(LanguagePair pair) =>
        pair.SourceLanguage != pair.TargetLanguage &&
        SupportedLanguages.Contains(pair.SourceLanguage) &&
        SupportedLanguages.Contains(pair.TargetLanguage);

    public string[] RequiredModels(LanguagePair pair) =>
        Supports(pair)
            ? new[] { pair.SourceLanguage, pair.TargetLanguage }
                .Where(code => code != "en")
                .Distinct()
                .ToArray()
            : [];

    public Task<bool> IsInstalledAsync(string model)
    {
        if (model == "en")
            return Task.FromResult(true);

        if (!SupportedLanguages.Contains(model))
            return Task.FromResult(false);

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            using var remote =
                MLKTranslateRemoteModel
                    .TranslateRemoteModelWithLanguage(model);

            return Models.IsModelDownloaded(remote);
        });
    }

    public async Task<bool> IsAvailableAsync(
        LanguagePair pair,
        CancellationToken cancellationToken = default)
    {
        if (!Supports(pair))
            return false;

        foreach (string model in RequiredModels(pair))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!await IsInstalledAsync(model))
                return false;
        }

        return true;
    }

    public async Task DownloadAsync(string model, IProgress<double>? progress)
    {
        if (!SupportedLanguages.Contains(model))
            throw new NotSupportedException(model);

        if (await IsInstalledAsync(model))
            return;

        using var remote =
            MLKTranslateRemoteModel
                .TranslateRemoteModelWithLanguage(model);

        using var conditions =
            new MLKModelDownloadConditions(false, false);

        using var downloadTask =
            await MainThread.InvokeOnMainThreadAsync(() =>
                Models.DownloadModel(remote, conditions));

        using var timeout =
            new CancellationTokenSource(TimeSpan.FromMinutes(3));

        try
        {
            while (!await IsInstalledAsync(model))
            {
                await Task.Delay(500, timeout.Token);
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException(
                $"Download did not complete: {model}");
        }
    }

    public async Task RemoveAsync(string model)
    {
        if (model == "en" || !await IsInstalledAsync(model))
            return;

        using var remote =
            MLKTranslateRemoteModel
                .TranslateRemoteModelWithLanguage(model);

        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            Models.DeleteDownloadedModel(remote, error =>
            {
                if (error != null)
                    completion.TrySetException(
                        new InvalidOperationException(
                            error.LocalizedDescription));
                else
                    completion.TrySetResult(true);
            });
        });

        await completion.Task;
    }

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await IsAvailableAsync(
                request.Pair, cancellationToken))
        {
            throw new InvalidOperationException(
                "The selected translation models are not installed.");
        }

        using var options = new MLKTranslatorOptions(
            request.Pair.SourceLanguage,
            request.Pair.TargetLanguage);

        using var translator =
            MLKTranslator.TranslatorWithOptions(options);
        var preparation = new TaskCompletionSource<bool>(
    TaskCreationOptions.RunContinuationsAsynchronously);

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            translator.DownloadModelIfNeededWithCompletion(error =>
            {
                if (error != null)
                {
                    Console.WriteLine($"MLKIT_ERROR: {error}");

                    preparation.TrySetException(
                        new InvalidOperationException(
                            error.LocalizedDescription));
                }
                else
                {
                    Console.WriteLine("MLKIT_READY");
                    preparation.TrySetResult(true);
                }
            });
        });

        await preparation.Task.WaitAsync(
            TimeSpan.FromMinutes(3), cancellationToken);

        var completion = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        cancellationToken.ThrowIfCancellationRequested();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            translator.TranslateText(request.Text, (result, error) =>
            {
                Console.WriteLine("MLKIT_CALLBACK_RECEIVED");
                Console.WriteLine($"MLKIT_RESULT: {result}");
                Console.WriteLine($"MLKIT_TRANSLATE_ERROR: {error}");
                if (error != null)
                    completion.TrySetException(
                        new InvalidOperationException(
                            error.LocalizedDescription));
                else if (result == null)
                    completion.TrySetException(
                        new InvalidOperationException(
                            "Translation returned no result."));
                else
                    completion.TrySetResult(result);
            });
        });

        string translated = await completion.Task.WaitAsync(
            TimeSpan.FromSeconds(30), cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        return new TranslationResult(translated, Id, true);
    }
}