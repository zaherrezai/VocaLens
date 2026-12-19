using VocaLens.Models;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>
/// Paints every recognized word box in one pass. The surface only covers the visible
/// viewport, so its cost does not grow with zoom or with the number of words on the page.
/// </summary>
internal sealed class ScanWordsDrawable : IDrawable
{
    /// <summary>The words of the current scan.</summary>
    internal IReadOnlyList<WordToken> Words { get; set; } = [];
    /// <summary>Photo pixels to screen points (includes zoom).</summary>
    internal double Scale { get; set; }
    /// <summary>How far the photo is scrolled to the right.</summary>
    internal double OffsetX { get; set; }
    /// <summary>How far the photo is scrolled down.</summary>
    internal double OffsetY { get; set; }

    /// <summary>Paints the boxes of all words inside the visible area.</summary>
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Scale <= 0 || Words.Count == 0) return;

        Color outline = ThemeColor("ThemeScanOutline");
        Color accent = ThemeColor("ThemeAccent");
        Color selected = ThemeColor("ThemeScanSelected");
        Color added = ThemeColor("ThemeScanAdded");

        foreach (WordToken word in Words)
        {
            var box = new RectF((float)(word.Bounds.X * Scale - OffsetX), (float)(word.Bounds.Y * Scale - OffsetY),
                (float)(word.Bounds.Width * Scale), (float)(word.Bounds.Height * Scale));
            if (!box.IntersectsWith(dirtyRect)) continue;

            bool isSelected = word.IsSelected;
            // Picked in the other mode (for example single words while phrases are being chosen): still shown,
            // with a dashed outline, so it is clear what was already taken.
            bool pickedInOtherMode = !isSelected && (word.IsPhraseMode ? word.IsWordSelected : word.IsPhraseSelected);
            if (isSelected || pickedInOtherMode || word.IsAdded)
            {
                canvas.FillColor = isSelected ? selected : added;
                canvas.FillRoundedRectangle(box, 3);
            }

            float stroke = 1f;
            if (isSelected) stroke = 2.5f;
            else if (pickedInOtherMode) stroke = 1.5f;
            canvas.StrokeColor = isSelected || pickedInOtherMode ? accent : outline;
            canvas.StrokeSize = stroke;
            canvas.StrokeDashPattern = pickedInOtherMode ? new float[] { 4f, 3f } : null;
            canvas.DrawRoundedRectangle(box.Inflate(-stroke / 2, -stroke / 2), 3);
        }
    }

    /// <summary>Reads a color of the current theme, with gray as fallback.</summary>
    private static Color ThemeColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color : Colors.SlateGray;
}
