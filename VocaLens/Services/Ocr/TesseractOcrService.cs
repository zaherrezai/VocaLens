#if !IOS
using Tesseract;
using VocaLens.Services.Packages;

namespace VocaLens.Services.Ocr;

/// <summary>OCR on Windows with Tesseract.</summary>
internal sealed class TesseractOcrService : IOcrService
{
    // Loading the language model and hashing it took a noticeable part of every scan. The engine is kept
    // for the language that was used last; one scan uses it at a time.
    private readonly SemaphoreSlim engineGate = new(1, 1);
    private TesseractEngine? engine;
    private string? enginePath;
    private string? engineLanguage;

    /// <inheritdoc/>
    public async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        byte[] pixels = buffer.ToArray();
        await engineGate.WaitAsync(cancellationToken);
        try
        {
            var engine = await EngineForAsync(language, cancellationToken);
            return await ReadWithEngineAsync(engine, pixels, language, cancellationToken);
        }
        finally
        {
            engineGate.Release();
        }
    }

    /// <summary>Returns the loaded engine for this language, or loads it the first time.</summary>
    private async Task<TesseractEngine> EngineForAsync(ScanLanguage language, CancellationToken cancellationToken)
    {
        if (engine != null && engineLanguage == language.Pack && File.Exists(enginePath)) return engine;

        // First use of this language in this session: verify the model file once, then keep it loaded.
        string modelPath = await ResourcePackageManager.Default.EnsureInstalledAsync(language.Package,
            cancellationToken: cancellationToken);
        engine?.Dispose();
        engine = new TesseractEngine(Path.GetDirectoryName(modelPath), language.Pack, EngineMode.Default);
        enginePath = modelPath;
        engineLanguage = language.Pack;
        return engine;
    }

    /// <summary>Reads all words and their positions from the image with the given engine.</summary>
    private static async Task<ScanResult> ReadWithEngineAsync(TesseractEngine engine, byte[] pixels,
        ScanLanguage language, CancellationToken cancellationToken)
    {
        using var img = Pix.LoadFromMemory(pixels);
        using var enlarged = OcrTextBuilder.ShouldEnlarge(img.Width, img.Height)
            ? await EnlargeAsync(pixels, img, cancellationToken) : null;
        using var page = engine.Process(enlarged ?? img);
        double scale = enlarged == null ? 1 : .5;
        var recognized = new OcrTextBuilder(LanguageRegistry.Default.Find(language.Code)?.RightToLeft == true);
        using var iterator = page.GetIterator();
        iterator.Begin();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var raw = iterator.GetText(PageIteratorLevel.Word)?.Trim();
            if (string.IsNullOrEmpty(raw) || !iterator.TryGetBoundingBox(PageIteratorLevel.Word, out var box)) continue;
            recognized.Append(raw, new Microsoft.Maui.Graphics.Rect(box.X1 * scale, box.Y1 * scale,
                box.Width * scale, box.Height * scale));
        } while (iterator.Next(PageIteratorLevel.Word));
        return new ScanResult(pixels, img.Width, img.Height, recognized.Text, recognized.Words);
    }

    private static async Task<Pix> EnlargeAsync(byte[] pixels, Pix img, CancellationToken token)
    {
#if WINDOWS
        try { return await EnlargeWindowsAsync(pixels, img.Width, img.Height, token); }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
#else
        await Task.CompletedTask;
#endif
        return img.Scale(2f, 2f);
    }

#if WINDOWS
    private static async Task<Pix> EnlargeWindowsAsync(byte[] pixels, int width, int height, CancellationToken token)
    {
        using var source = new MemoryStream(pixels, writable: false);
        using var input = source.AsRandomAccessStream();
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(input);
        var transform = new Windows.Graphics.Imaging.BitmapTransform
        {
            ScaledWidth = (uint)width * 2,
            ScaledHeight = (uint)height * 2,
            InterpolationMode = Windows.Graphics.Imaging.BitmapInterpolationMode.Cubic
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied, transform,
            Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation,
            Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
        using var output = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(
            Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, output);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        output.Seek(0);
        using var stream = output.AsStreamForRead();
        using var scaled = new MemoryStream();
        await stream.CopyToAsync(scaled, token);
        return Pix.LoadFromMemory(scaled.ToArray());
    }
#endif
}
#endif
