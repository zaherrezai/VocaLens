
namespace VocaLens.Services.Ocr;

/// <summary>Reads words and their positions from an image.</summary>
internal interface IOcrService
{
    Task<ScanResult> ReadAsync(Stream input, ScanLanguage language, CancellationToken cancellationToken = default);
}
