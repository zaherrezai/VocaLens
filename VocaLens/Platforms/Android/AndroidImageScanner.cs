using Android.Graphics;
using Android.Gms.Extensions;
using VocaLens.Services.Ocr;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace VocaLens.Services;

/// <summary>Recognizes text in a photo with Google ML Kit on Android.</summary>
internal static class AndroidImageScanner
{
    /// <summary>Recognizes Latin text on device.</summary>
    internal static async Task<ScanResult> ReadAsync(byte[] pixels)
    {
        using var stream = new MemoryStream(pixels, false);
        using var metadata = new AndroidX.ExifInterface.Media.ExifInterface(stream);
        bool oriented = metadata.IsFlipped || metadata.RotationDegrees != 0;
        var (decoded, resized) = await DecodeAsync(pixels, metadata.IsFlipped, metadata.RotationDegrees);
        using var bitmap = decoded;
        if (resized || oriented)
        {
            using var preview = new MemoryStream();
            await bitmap.CompressAsync(Bitmap.CompressFormat.Png!, 100, preview);
            pixels = preview.ToArray();
        }
        using var enlarged = OcrTextBuilder.ShouldEnlarge(bitmap.Width, bitmap.Height)
            ? Bitmap.CreateScaledBitmap(bitmap, bitmap.Width * 2, bitmap.Height * 2, true) : null;
        using var input = InputImage.FromBitmap(enlarged ?? bitmap, 0);
        double scale = enlarged == null ? 1 : .5;
        using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
        try
        {
            using var result = await recognizer.Process(input).AsAsync<Text>();
            var text = new OcrTextBuilder();
            foreach (var block in result.TextBlocks)
            foreach (var line in block.Lines)
            foreach (var element in line.Elements)
            {
                var raw = element.Text;
                using var box = element.BoundingBox;
                if (string.IsNullOrEmpty(raw) || box == null) continue;
                text.Append(raw, new Microsoft.Maui.Graphics.Rect(box.Left * scale, box.Top * scale,
                    box.Width() * scale, box.Height() * scale));
            }
            return new ScanResult(pixels, bitmap.Width, bitmap.Height, text.Text, text.Words);
        }
        finally { recognizer.Close(); }
    }

    private static Task<(Bitmap Bitmap, bool Resized)> DecodeAsync(byte[] pixels, bool flipped, int rotation) => Task.Run(async () =>
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            return DecodeWithImageDecoder(pixels);

        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        await BitmapFactory.DecodeByteArrayAsync(pixels, 0, pixels.Length, bounds);
        int sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / sample > 3200) sample *= 2;
        using var options = new BitmapFactory.Options { InSampleSize = sample };
        using var decoded = await BitmapFactory.DecodeByteArrayAsync(pixels, 0, pixels.Length, options)
            ?? throw new InvalidDataException("Invalid image.");
        using var transform = new Matrix();
        if (flipped) transform.PostScale(-1f, 1f);
        transform.PostRotate(rotation);
        var oriented = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, transform, false)
            ?? throw new InvalidDataException("Invalid image dimensions.");
        // CreateBitmap may return its input when the transform is an identity.
        return (ReferenceEquals(oriented, decoded) ? decoded.Copy(Bitmap.Config.Argb8888!, false)! : oriented, sample != 1);
    });

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    private static (Bitmap Bitmap, bool Resized) DecodeWithImageDecoder(byte[] pixels)
    {
        using var buffer = Java.Nio.ByteBuffer.Wrap(pixels)!;
        using var source = ImageDecoder.CreateSource(buffer);
        using var settings = new ScanDecodeSettings();
        // ImageDecoder applies EXIF orientation and can scale directly to the desired dimensions.
        return (ImageDecoder.DecodeBitmap(source, settings), settings.Resized);
    }

    /// <summary>Asks Android to decode the photo in a size and format ML Kit can read.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    private sealed class ScanDecodeSettings : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        private const int MaxEdge = 4096;
        internal bool Resized { get; private set; }

        /// <summary>Sets the decode size and format before Android decodes the photo.</summary>
        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            decoder.Allocator = ImageDecoderAllocator.Software;
            using var size = info.Size;
            int edge = Math.Max(size.Width, size.Height);
            if (edge <= MaxEdge) return;
            double scale = (double)MaxEdge / edge;
            decoder.SetTargetSize(Math.Max(1, (int)Math.Round(size.Width * scale)),
                Math.Max(1, (int)Math.Round(size.Height * scale)));
            Resized = true;
        }
    }
}
