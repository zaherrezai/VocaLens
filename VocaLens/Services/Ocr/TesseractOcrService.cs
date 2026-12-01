using System.Text.RegularExpressions;
using Tesseract;
using VocaLens.Services.Packages;
using VocaLens.ViewModels;

namespace VocaLens.Services.Ocr;

internal sealed class TesseractOcrService : IOcrService
{
    public async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        byte[] pixels = buffer.ToArray();
        string modelPath = await ResourcePackageManager.Default.EnsureInstalledAsync(language.Package,
            cancellationToken: cancellationToken);
        using var engine = new TesseractEngine(Path.GetDirectoryName(modelPath), language.Pack, EngineMode.Default);
        using var img = Pix.LoadFromMemory(pixels);
        using var page = engine.Process(img);
        var recognized = new System.Text.StringBuilder();
        var words = new List<WordToken>();
        using var iterator = page.GetIterator();
        iterator.Begin();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var raw = iterator.GetText(PageIteratorLevel.Word)?.Trim();
            if (string.IsNullOrEmpty(raw) || !iterator.TryGetBoundingBox(PageIteratorLevel.Word, out var box)) continue;
            if (recognized.Length > 0) recognized.Append(' ');
            int start = recognized.Length;
            recognized.Append(raw);
            var match = Regex.Match(raw, @"\p{L}+(?:[-’']\p{L}+)*");
            if (match.Success)
                words.Add(new WordToken(match.Value, words.Count, start + match.Index, match.Length)
                {
                    Bounds = new Microsoft.Maui.Graphics.Rect(box.X1, box.Y1, box.Width, box.Height)
                });
        } while (iterator.Next(PageIteratorLevel.Word));
        return new ScanResult(pixels, img.Width, img.Height, recognized.ToString(), words);
    }
}
