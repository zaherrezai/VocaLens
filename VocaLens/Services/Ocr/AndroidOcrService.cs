
namespace VocaLens.Services.Ocr;

#if ANDROID
/// <summary>OCR on Android through ML Kit.</summary>
internal sealed class AndroidOcrService : IOcrService
{
    /// <inheritdoc/>
    public async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        return await AndroidImageScanner.ReadAsync(buffer.ToArray());
    }
}
#endif
