using VocaLens.Models;
using VocaLens.Services.Ocr;

namespace VocaLens.Services;

/// <summary>Result of reading an image: the image, its size, the full text and the words with positions.</summary>
internal sealed record ScanResult(byte[] Pixels, int Width, int Height, string Text, List<WordToken> Words);

/// <summary>Reads text from an image with the OCR engine of the current platform.</summary>
internal static class ImageScanner
{
    private static readonly IOcrService Service =
#if ANDROID
        new AndroidOcrService();
#else
        new TesseractOcrService();
#endif

    /// <summary>Reads the text and word positions from an image.</summary>
    internal static Task<ScanResult> ReadAsync(Stream input, ScanLanguage language) =>
        Task.Run(() => Service.ReadAsync(input, language));
}
