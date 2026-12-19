using Android.Gms.Extensions;
using Xamarin.Google.MLKit.Common.Model;
using Xamarin.Google.MLKit.NL.Translate;

namespace VocaLens.Services.Translation;

/// <summary>Offline translation with Google ML Kit models on Android.</summary>
internal sealed class AndroidOfflineTranslator : IOfflineModelProvider
{
    internal static readonly AndroidOfflineTranslator Instance = new();
    private static RemoteModelManager Models => RemoteModelManager.Instance!;
    /// <inheritdoc/>
    public string Id => "mlkit-translate";
    /// <inheritdoc/>
    public string Name => "Google ML Kit";
    /// <inheritdoc/>
    public string Profile => "Compact multilingual";
    /// <inheritdoc/>
    public string ModelName(string model) => LanguageRegistry.Default.Find(model)?.Name ?? model;

    /// <inheritdoc/>
    public bool Supports(LanguagePair pair) =>
        pair.SourceLanguage != pair.TargetLanguage &&
        TranslateLanguage.FromLanguageTag(pair.SourceLanguage) != null &&
        TranslateLanguage.FromLanguageTag(pair.TargetLanguage) != null;

    /// <inheritdoc/>
    public string[] RequiredModels(LanguagePair pair) => Supports(pair)
        ? new[] { pair.SourceLanguage, pair.TargetLanguage }.Where(code => code != "en").ToArray()
        : [];

    /// <inheritdoc/>
    public async Task<bool> IsInstalledAsync(string model)
    {
        using var remote = new TranslateRemoteModel.Builder(model).Build();
        using var ready = await Models.IsModelDownloaded(remote).AsAsync<Java.Lang.Boolean>();
        return ready.BooleanValue();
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

    /// <inheritdoc/>
    public async Task DownloadAsync(string model, IProgress<double>? progress)
    {
        if (await IsInstalledAsync(model)) return;
        using var remote = new TranslateRemoteModel.Builder(model).Build();
        using var conditions = new DownloadConditions.Builder().Build();
        await Models.Download(remote, conditions).AsAsync().WaitAsync(TimeSpan.FromMinutes(3));
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(string model)
    {
        using var remote = new TranslateRemoteModel.Builder(model).Build();
        await Models.DeleteDownloadedModel(remote).AsAsync();
    }

    /// <inheritdoc/>
    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default)
    {
        if (!await IsAvailableAsync(request.Pair, cancellationToken))
            throw new InvalidOperationException("The selected translation models are not installed.");
        using var options = new TranslatorOptions.Builder()
            .SetSourceLanguage(request.Pair.SourceLanguage).SetTargetLanguage(request.Pair.TargetLanguage).Build();
        using var translator = Xamarin.Google.MLKit.NL.Translate.Translation.GetClient(options);
        try
        {
            using var result = await translator.Translate(request.Text).AsAsync<Java.Lang.String>();
            cancellationToken.ThrowIfCancellationRequested();
            return new(result.ToString(), Id, true);
        }
        finally { translator.Close(); }
    }
}
