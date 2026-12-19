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
        // The recognizer gets its own picture (enlarged when small, marker colours and shadows removed).
        // "pixels" stays untouched for display.
        using var prepared = await PrepareAsync(pixels, img, OcrTextBuilder.ShouldEnlarge(img.Width, img.Height),
            cancellationToken);
        using var page = engine.Process(prepared ?? img);
        double scale = prepared == null ? 1 : (double)img.Width / prepared.Width;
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

    /// <summary>
    /// Builds the picture for the recognizer: enlarged when small, marker colors and shadows removed.
    /// Returns null when the original picture can be used as it is.
    /// </summary>
    private static async Task<Pix?> PrepareAsync(byte[] pixels, Pix img, bool enlarge, CancellationToken token)
    {
#if WINDOWS
        try
        {
            // null: light text on a dark page, which is only enlarged, as before
            return await PrepareWindowsAsync(pixels, img.Width, img.Height, enlarge, token) ??
                (enlarge ? await EnlargeWindowsAsync(pixels, img.Width, img.Height, token) : null);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
#else
        await Task.CompletedTask;
#endif
        return enlarge ? img.Scale(2f, 2f) : null;
    }

#if WINDOWS
    /// <summary>Windows: decodes the image, turns it into clean gray text on white. Null for light text on a dark page.</summary>
    private static async Task<Pix?> PrepareWindowsAsync(byte[] pixels, int width, int height, bool enlarge,
        CancellationToken token)
    {
        using var source = new MemoryStream(pixels, writable: false);
        using var input = source.AsRandomAccessStream();
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(input);
        int factor = enlarge ? 2 : 1;
        var transform = new Windows.Graphics.Imaging.BitmapTransform
        {
            ScaledWidth = (uint)(width * factor),
            ScaledHeight = (uint)(height * factor),
            InterpolationMode = Windows.Graphics.Imaging.BitmapInterpolationMode.Cubic
        };
        var data = await decoder.GetPixelDataAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied, transform,
            Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation,
            Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
        token.ThrowIfCancellationRequested();
        byte[] bgra = data.DetachPixelData();
        // Transparent areas become white paper.
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int rest = 255 - bgra[i + 3];
            if (rest == 0) continue;
            bgra[i] = (byte)Math.Min(255, bgra[i] + rest);
            bgra[i + 1] = (byte)Math.Min(255, bgra[i + 1] + rest);
            bgra[i + 2] = (byte)Math.Min(255, bgra[i + 2] + rest);
        }
        int w = width * factor, h = height * factor;
        var packed = new int[w * h];
        Buffer.BlockCopy(bgra, 0, packed, 0, bgra.Length);
        if (!OcrImagePreparer.ToGray(packed, w, h)) return null;
        token.ThrowIfCancellationRequested();
        return Pix.LoadFromMemory(OcrImagePreparer.ToBmp(packed, w, h));
    }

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
