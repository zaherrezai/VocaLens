using VocaLens.Services.Ocr;
using VocaLens.ViewModels;

namespace VocaLens.Services;

internal sealed record ScanResult(byte[] Pixels, int Width, int Height, string Text, List<WordToken> Words);

internal static class ImageScanner
{
    private static readonly IOcrService Service =
#if ANDROID
        new AndroidOcrService();
#else
        new TesseractOcrService();
#endif

    internal static async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language) // Recognizes words and their bounds
    {
        return await Service.ReadAsync(input, language);
    }
}
