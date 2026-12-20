#if IOS
using CoreGraphics;
using Foundation;
using UIKit;
using Vision;
using Microsoft.Maui.Graphics;
using VocaLens.Models;

namespace VocaLens.Services.Ocr;

/// <summary>OCR on iPhone with Apple Vision.</summary>
internal sealed class IosOcrService : IOcrService
{
    /// <inheritdoc/>
    public async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        byte[] pixels = buffer.ToArray();

        using var data = NSData.FromArray(pixels);
        using var original = UIImage.LoadFromData(data) ?? throw new InvalidDataException("Invalid image.");

        // Photos from the camera are often stored sideways with a "rotate" note. Vision reads the stored
        // pixels, so the picture is turned upright first; the upright copy is also the one shown on screen,
        // so the word boxes match it.
        using var upright = MakeUpright(original);
        if (!ReferenceEquals(upright, original))
            pixels = upright.AsJPEG(0.92f)?.ToArray() ?? pixels;
        if (upright.CGImage is not { } cgImage) throw new InvalidDataException("Invalid image.");

        int width = (int)cgImage.Width;
        int height = (int)cgImage.Height;

        using var request = new VNRecognizeTextRequest(null)
        {
            RecognitionLevel = VNRequestTextRecognitionLevel.Accurate,
            UsesLanguageCorrection = true
        };
        SetRecognitionLanguage(request, language.Code);

        using var handler = new VNImageRequestHandler(cgImage, new VNImageOptions());
        cancellationToken.ThrowIfCancellationRequested();
        if (!handler.Perform(new VNRequest[] { request }, out var error))
            throw new InvalidOperationException(error?.LocalizedDescription ?? "OCR failed.");

        var recognized = new OcrTextBuilder(LanguageRegistry.Default.Find(language.Code)?.RightToLeft == true);
        var results = request.GetResults<VNRecognizedTextObservation>();
        if (results != null)
        {
            foreach (var observation in results)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = observation.TopCandidates(1).FirstOrDefault();
                if (candidate == null) continue;

                // Vision measures from the bottom left corner (0 to 1); the app measures pixels from the top left.
                var box = observation.BoundingBox;
                var bounds = new Rect(
                    box.X * width,
                    (1 - box.Y - box.Height) * height,
                    box.Width * width,
                    box.Height * height);
                recognized.Append(candidate.String, bounds);
            }
        }

        return new ScanResult(pixels, width, height, recognized.Text, recognized.Words);
    }

    /// <summary>Returns the image itself when it is already upright, otherwise an upright copy.</summary>
    private static UIImage MakeUpright(UIImage image)
    {
        if (image.Orientation == UIImageOrientation.Up) return image;

        var format = new UIGraphicsImageRendererFormat { Scale = image.CurrentScale };
        using var renderer = new UIGraphicsImageRenderer(image.Size, format);
        return renderer.CreateImage(_ => image.Draw(CGPoint.Empty));
    }

    /// <summary>
    /// Tells Vision which language the text is in (for example "de" becomes "de-DE"), so it corrects words
    /// in the right language. Languages Vision does not know are left out; it then guesses by itself.
    /// </summary>
    private static void SetRecognitionLanguage(VNRecognizeTextRequest request, string languageCode)
    {
        try
        {
            NSString[] languages = request.GetSupportedRecognitionLanguages(out NSError? error) ?? [];
            if (error != null) return;
            List<string> supported = new List<string>();
            foreach (NSString language in languages)
                supported.Add(language.ToString());
            string? match = supported.FirstOrDefault(code =>
                code.Equals(languageCode, StringComparison.OrdinalIgnoreCase) ||
                code.StartsWith(languageCode + "-", StringComparison.OrdinalIgnoreCase));
            if (match != null) request.RecognitionLanguages = new[] { match };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }
}
#endif
