using VocaLens.Models;
using VocaLens.Services.Ocr;

namespace VocaLens.Services;

/// <summary>Result of reading an image: the image, its size, the full text and the words with positions.</summary>
internal sealed record ScanResult(byte[] Pixels, int Width, int Height, string Text, List<WordToken> Words);

/// <summary>Reads text from an image.</summary>
internal interface IImageScanner
{
    /// <summary>Reads the text and word positions from an image.</summary>
    Task<ScanResult> ReadAsync(Stream input, ScanLanguage language);
}

/// <summary>Reads text from an image with the OCR engine of the current platform.</summary>
internal sealed class ImageScanner : IImageScanner
{
    private readonly IOcrService ocr =
#if ANDROID
        new AndroidOcrService();
#elif IOS
        new IosOcrService();
#else
        new TesseractOcrService();
#endif

    /// <summary>Reads the text and word positions from an image.</summary>
    public Task<ScanResult> ReadAsync(Stream input, ScanLanguage language) =>
        Task.Run(() => ocr.ReadAsync(input, language));
}
