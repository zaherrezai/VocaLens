using Android.Graphics;
using Android.Gms.Extensions;
using System.Text;
using System.Text.RegularExpressions;
using VocaLens.ViewModels;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace VocaLens.Services;

internal static class AndroidImageScanner
{
    internal static async Task<ScanResult> ReadAsync(byte[] pixels) // Recognizes Latin text on device
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        await BitmapFactory.DecodeByteArrayAsync(pixels, 0, pixels.Length, bounds);
        int sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / sample > 3200) sample *= 2;
        using var options = new BitmapFactory.Options { InSampleSize = sample };
        using var decoded = await BitmapFactory.DecodeByteArrayAsync(pixels, 0, pixels.Length, options)
            ?? throw new InvalidDataException("Invalid image.");
        using var stream = new MemoryStream(pixels, false);
        using var metadata = new AndroidX.ExifInterface.Media.ExifInterface(stream);
        using var transform = new Matrix();
        if (metadata.IsFlipped) transform.PostScale(-1f, 1f);
        transform.PostRotate(metadata.RotationDegrees);
        using var bitmap = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, transform, false)
            ?? throw new InvalidDataException("Invalid image dimensions.");
        if (sample != 1 || !transform.IsIdentity)
        {
            using var preview = new MemoryStream();
            await bitmap.CompressAsync(Bitmap.CompressFormat.Png!, 100, preview);
            pixels = preview.ToArray();
        }
        using var input = InputImage.FromBitmap(bitmap, 0);
        using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
        try
        {
            using var result = await recognizer.Process(input).AsAsync<Text>();
            var text = new StringBuilder();
            var words = new List<WordToken>();
            foreach (var block in result.TextBlocks)
            foreach (var line in block.Lines)
            foreach (var element in line.Elements)
            {
                var raw = element.Text;
                using var box = element.BoundingBox;
                if (string.IsNullOrEmpty(raw) || box == null) continue;
                if (text.Length > 0) text.Append(' ');
                int start = text.Length;
                text.Append(raw);
                var match = Regex.Match(raw, @"\p{L}+(?:[-’']\p{L}+)*");
                if (match.Success)
                    words.Add(new WordToken(match.Value, words.Count, start + match.Index, match.Length)
                    {
                        Bounds = new Microsoft.Maui.Graphics.Rect(box.Left, box.Top, box.Width(), box.Height())
                    });
            }
            return new ScanResult(pixels, bitmap.Width, bitmap.Height, text.ToString(), words);
        }
        finally { recognizer.Close(); }
    }
}
