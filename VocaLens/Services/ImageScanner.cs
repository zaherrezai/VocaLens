using System.Text.RegularExpressions;
using Tesseract;
using VocaLens.ViewModels;

namespace VocaLens.Services;

internal sealed record ScanResult(byte[] Pixels, int Width, int Height, string Text, List<WordToken> Words);

internal static class ImageScanner
{
    internal static async Task<ScanResult> ReadAsync(Stream input, ScanLanguage language) // Recognizes words and their bounds
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);
        var pixels = buffer.ToArray();
#if ANDROID
        return await AndroidImageScanner.ReadAsync(pixels);
#else
        await ScanLanguages.PrepareAsync(language, false);
        using var engine = new TesseractEngine(ScanLanguages.DirectoryPath, language.Pack, EngineMode.Default);
        using var img = Pix.LoadFromMemory(pixels);
        using var page = engine.Process(img);
        var recognized = new System.Text.StringBuilder();
        var words = new List<WordToken>();
        using var iterator = page.GetIterator();
        iterator.Begin();
        do
        {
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
#endif
    }
}
