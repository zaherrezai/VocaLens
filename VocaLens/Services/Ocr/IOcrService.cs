using VocaLens.ViewModels;

namespace VocaLens.Services.Ocr;

internal interface IOcrService
{
    Task<ScanResult> ReadAsync(Stream input, ScanLanguage language, CancellationToken cancellationToken = default);
}
