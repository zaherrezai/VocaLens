using VocaLens.Models;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Maui.Graphics;

namespace VocaLens.Services.Ocr;

/// <summary>Turns OCR output into words with positions and readable text in reading order.</summary>
internal sealed class OcrTextBuilder(bool rightToLeft = false)
{
    private static readonly Regex WordPattern = new(@"\p{L}[\p{L}\p{M}]*(?:(?:[|¦]|[---'’])\p{L}[\p{L}\p{M}]*)*");
    private readonly StringBuilder text = new();

    internal List<WordToken> Words { get; } = [];
    internal string Text => text.ToString();

    // Screenshots of full pages often have small characters even when the text looks sharp on screen.
    /// <summary>True when the image is small enough that enlarging it helps OCR.</summary>
    internal static bool ShouldEnlarge(int width, int height) => Math.Max(width, height) <= 1600;

    /// <summary>Adds one recognized word with its position.</summary>
    internal void Append(string raw, Rect bounds)
    {
        if (text.Length > 0) text.Append(' ');
        int offset = text.Length;
        text.Append(raw);
        var matches = WordPattern.Matches(raw);
        foreach (Match match in matches)
        {
            // Some OCR elements contain several words but expose only one box.
            var selection = bounds;
            if (matches.Count > 1)
            {
                double characterWidth = bounds.Width / raw.Length;
                int start = rightToLeft ? raw.Length - match.Index - match.Length : match.Index;
                selection = new Rect(bounds.X + start * characterWidth, bounds.Y,
                    match.Length * characterWidth, bounds.Height);
            }
            string word = match.Value.Replace("|", "").Replace("¦", "");
            Words.Add(new WordToken(word, Words.Count, offset + match.Index, match.Length) { Bounds = selection });
        }
    }
}
