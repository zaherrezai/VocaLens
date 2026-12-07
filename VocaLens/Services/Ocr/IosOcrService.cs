#if IOS
using Foundation;
using UIKit;
using Vision;
using Microsoft.Maui.Graphics;
using VocaLens.ViewModels;

namespace VocaLens.Services.Ocr;

internal sealed class IosOcrService : IOcrService
{
    public async Task<ScanResult> ReadAsync(
        Stream input,
        ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);

        byte[] pixels = buffer.ToArray();

        using var data = NSData.FromArray(pixels);
        using var image = UIImage.LoadFromData(data);

        if (image?.CGImage is not { } cgImage)
            throw new InvalidDataException("Invalid image.");

        int width = (int)cgImage.Width;
        int height = (int)cgImage.Height;

        using var request = new VNRecognizeTextRequest(null)
        {
            RecognitionLevel = VNRequestTextRecognitionLevel.Accurate,
            UsesLanguageCorrection = true
        };

        using var handler = new VNImageRequestHandler(
            cgImage,
            new VNImageOptions());

        cancellationToken.ThrowIfCancellationRequested();

        if (!handler.Perform(new VNRequest[] { request }, out var error))
            throw new InvalidOperationException(
                error?.LocalizedDescription ?? "OCR failed.");

        var recognized = new OcrTextBuilder(
            LanguageRegistry.Default.Find(language.Code)?.RightToLeft == true);

        var results = request.GetResults<VNRecognizedTextObservation>();

        if (results != null)
        {
            foreach (var observation in results)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var candidate = observation.TopCandidates(1)
                    .FirstOrDefault();

                if (candidate == null)
                    continue;

                var box = observation.BoundingBox;

                var bounds = new Rect(
                    box.X * width,
                    (1 - box.Y - box.Height) * height,
                    box.Width * width,
                    box.Height * height);

                recognized.Append(candidate.String, bounds);
            }
        }

        return new ScanResult(
            pixels,
            width,
            height,
            recognized.Text,
            recognized.Words);
    }
}
#endif