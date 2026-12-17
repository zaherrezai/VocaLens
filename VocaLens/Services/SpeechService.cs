namespace VocaLens.Services;

/// <summary>What happened when the app tried to read a text aloud.</summary>
internal enum SpeechResult
{
    Spoken,
    Cancelled,
    NoVoice,
    Failed
}

/// <summary>Reads words aloud with the device's text-to-speech voices.</summary>
internal interface ISpeechService
{
    /// <summary>Reads <paramref name="text"/> aloud with a voice for <paramref name="language"/> (for example "de").</summary>
    Task<SpeechResult> SpeakAsync(string text, string language, CancellationToken token);
}

/// <inheritdoc cref="ISpeechService"/>
internal sealed class SpeechService : ISpeechService
{
    /// <inheritdoc/>
    public async Task<SpeechResult> SpeakAsync(string text, string language, CancellationToken token)
    {
        try
        {
            var locales = await TextToSpeech.Default.GetLocalesAsync();
            token.ThrowIfCancellationRequested();
            var voice = locales.FirstOrDefault(locale =>
                locale.Language.Split('-', '_')[0].Equals(language, StringComparison.OrdinalIgnoreCase));
            if (voice == null) return SpeechResult.NoVoice;
            await TextToSpeech.Default.SpeakAsync(text, new SpeechOptions { Locale = voice }, token);
            return SpeechResult.Spoken;
        }
        catch (OperationCanceledException) { return SpeechResult.Cancelled; }
        catch (Exception) when (token.IsCancellationRequested) { return SpeechResult.Cancelled; }
        catch (Exception) { return SpeechResult.Failed; }
    }
}
