using VocaLens.ViewModels;

namespace VocaLens.Services.Ocr;

#if ANDROID
internal sealed class AndroidOcrService : IOcrService
{
    public async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        return await AndroidImageScanner.ReadAsync(buffer.ToArray());
    }
}
#endif
