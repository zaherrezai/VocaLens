namespace VocaLens.Services.Ocr;

/// <summary>
/// Builds the picture that only the text recognizer sees. The picture shown to the user is never changed.
/// Marker ink and uneven light are removed by estimating the local background colour (paper or highlight)
/// for every colour channel and dividing it out, which leaves dark text on a white page in grey tones.
/// </summary>
internal static class OcrImagePreparer
{
    private const int WorkEdge = 1000;       // the background is estimated on a copy of at most this size
    private const int WindowDivisor = 120;  // the wide window: larger than the stroke of a heading
    private const int NarrowRadius = 2;     // the narrow window: larger than the stroke of body text

    /// <summary>
    /// Replaces 32-bit pixels with grey, in place. Blue is the lowest byte, then green, red and alpha,
    /// which is how Android packs colours and how Windows orders the bytes of a BGRA buffer.
    /// Returns false, leaving the pixels alone, for a picture of light text on a dark page.
    /// </summary>
    internal static bool ToGray(int[] pixels, int width, int height)
    {
        int step = (Math.Max(width, height) + WorkEdge - 1) / WorkEdge;
        int smallWidth = Math.Max(1, width / step), smallHeight = Math.Max(1, height / step);
        // The small copy of each colour: average of each block
        var planes = new float[3][];
        Parallel.For(0, 3, channel =>
        {
            var plane = new float[smallWidth * smallHeight];
            int shift = channel * 8;
            for (int y = 0; y < smallHeight; y++)
            for (int x = 0; x < smallWidth; x++)
            {
                int sum = 0;
                for (int dy = 0; dy < step; dy++)
                {
                    int at = (y * step + dy) * width + x * step;
                    for (int dx = 0; dx < step; dx++) sum += (pixels[at + dx] >> shift) & 0xFF;
                }
                plane[y * smallWidth + x] = sum / (float)(step * step);
            }
            planes[channel] = plane;
        });

        int count = smallWidth * smallHeight;
        int wide = Math.Max(3, (int)Math.Round(Math.Max(smallWidth, smallHeight) / (double)WindowDivisor));
        // Two guesses of the background colour. "Wide" survives thick letters but lets paper leak into a thin
        // marker line; "narrow" follows thin marker lines but keeps the colour of thick letters.
        var wideGuess = new float[3][];
        var narrowGuess = new float[3][];
        Parallel.For(0, 6, i =>
        {
            int radius = i < 3 ? wide : NarrowRadius;
            var plane = Slide(planes[i % 3], smallWidth, smallHeight, radius, 1);   // brightest nearby value: removes dark text
            plane = Slide(plane, smallWidth, smallHeight, radius, -1);              // puts the edges of coloured areas back
            (i < 3 ? wideGuess : narrowGuess)[i % 3] = plane;
        });

        // A marker line is a coloured area that is not dark and is much longer than a letter stroke is thick.
        var marker = new float[count];
        for (int i = 0; i < count; i++)
        {
            float wideLuma = Luma(wideGuess, i), narrowLuma = Luma(narrowGuess, i);
            bool coloured = narrowGuess[0][i] < .9f * wideGuess[0][i] || narrowGuess[1][i] < .9f * wideGuess[1][i] ||
                narrowGuess[2][i] < .9f * wideGuess[2][i];
            marker[i] = coloured && narrowLuma >= .4f * wideLuma ? 1 : 0;
        }
        marker = SlideRows(marker, smallWidth, smallHeight, wide * 2, -1);
        marker = SlideRows(marker, smallWidth, smallHeight, wide * 2, 1);
        var background = new float[3][];
        for (int channel = 0; channel < 3; channel++)
        {
            var plane = new float[count];
            for (int i = 0; i < count; i++)
                plane[i] = marker[i] > 0 ? narrowGuess[channel][i] : wideGuess[channel][i];
            background[channel] = Slide(plane, smallWidth, smallHeight, 1, 0);
        }

        // Light text on a dark background (dark mode, banners) would be erased by dividing by the background
        // above, because that background follows whatever is brightest. Text always covers less area than
        // what it is printed on, so where most of an area is on the dark side, the text is the light part.
        // Such areas keep their plain grey tones, and a picture that is mostly like that is not changed at all.
        var luma = new float[count];
        for (int i = 0; i < count; i++) luma[i] = Luma(planes, i);
        var darkest = Slide(luma, smallWidth, smallHeight, wide, -1);
        var lightSide = new float[count];
        var busy = new float[count];      // 1 where there is something to read
        double lightTotal = 0, busyTotal = 0;
        for (int i = 0; i < count; i++)
        {
            float span = Luma(background, i) - darkest[i];
            if (span < 25f) continue;
            busy[i] = 1;
            lightSide[i] = luma[i] > darkest[i] + span * .35f ? 1 : 0;
            busyTotal++;
            lightTotal += lightSide[i];
        }
        if (busyTotal > 0 && lightTotal / busyTotal < .6) return false;
        lightSide = Slide(lightSide, smallWidth, smallHeight, wide * 3, 0);
        busy = Slide(busy, smallWidth, smallHeight, wide * 3, 0);
        // A surface much darker than the paper around it (a banner, a photo) is not marker ink either.
        var surface = new float[count];
        for (int i = 0; i < count; i++) surface[i] = Luma(background, i);
        var paper = Slide(Slide(surface, smallWidth, smallHeight, wide * 8, 1), smallWidth, smallHeight, wide * 2, 0);
        var trust = new float[count];     // 1 = dark text on a light background, 0 = keep the plain grey tones
        for (int i = 0; i < count; i++)
        {
            float vote = busy[i] < .002f ? 1 : Math.Clamp((lightSide[i] / busy[i] - .5f) / .2f, 0f, 1f);
            float bright = Math.Clamp((surface[i] / Math.Max(1f, paper[i]) - .4f) / .1f, 0f, 1f);
            trust[i] = Math.Min(vote, bright);
        }
        trust = Slide(trust, smallWidth, smallHeight, 1, 0);

        float[] blue = background[0], green = background[1], red = background[2];
        var x0s = new int[width];
        var x1s = new int[width];
        var fxs = new float[width];
        for (int x = 0; x < width; x++)
        {
            float sx = Math.Clamp((x + .5f) / step - .5f, 0, smallWidth - 1);
            x0s[x] = (int)sx;
            x1s[x] = Math.Min(smallWidth - 1, x0s[x] + 1);
            fxs[x] = sx - x0s[x];
        }
        Parallel.For(0, height, y =>
        {
            // Position of this row between two rows of the small copy
            float sy = Math.Clamp((y + .5f) / step - .5f, 0, smallHeight - 1);
            int y0 = (int)sy, y1 = Math.Min(smallHeight - 1, y0 + 1);
            float fy = sy - y0;
            int top = y0 * smallWidth, bottom = y1 * smallWidth, row = y * width;
            for (int x = 0; x < width; x++)
            {
                float fx = fxs[x];
                int a = top + x0s[x], b = top + x1s[x], c = bottom + x0s[x], d = bottom + x1s[x];
                float wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
                int pixel = pixels[row + x];
                float nb = (pixel & 0xFF) / Math.Max(8f, blue[a] * wa + blue[b] * wb + blue[c] * wc + blue[d] * wd);
                float ng = ((pixel >> 8) & 0xFF) / Math.Max(8f, green[a] * wa + green[b] * wb + green[c] * wc + green[d] * wd);
                float nr = ((pixel >> 16) & 0xFF) / Math.Max(8f, red[a] * wa + red[b] * wb + red[c] * wc + red[d] * wd);
                float clean = .299f * Math.Min(1f, nr) + .587f * Math.Min(1f, ng) + .114f * Math.Min(1f, nb);
                float plain = (.299f * ((pixel >> 16) & 0xFF) + .587f * ((pixel >> 8) & 0xFF) + .114f * (pixel & 0xFF)) / 255f;
                float sure = trust[a] * wa + trust[b] * wb + trust[c] * wc + trust[d] * wd;
                int gray = (int)((clean * sure + plain * (1 - sure)) * 255f);
                pixels[row + x] = unchecked((int)0xFF000000) | (gray << 16) | (gray << 8) | gray;
            }
        });
        return true;
    }

    /// <summary>An uncompressed 8-bit grey bitmap file of pixels that <see cref="ToGray"/> has processed.</summary>
    internal static byte[] ToBmp(int[] grayPixels, int width, int height)
    {
        int stride = (width + 3) & ~3, offset = 54 + 256 * 4;
        var file = new byte[offset + stride * height];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BitConverter.TryWriteBytes(file.AsSpan(2), file.Length);
        BitConverter.TryWriteBytes(file.AsSpan(10), offset);
        BitConverter.TryWriteBytes(file.AsSpan(14), 40);
        BitConverter.TryWriteBytes(file.AsSpan(18), width);
        BitConverter.TryWriteBytes(file.AsSpan(22), -height);   // rows from top to bottom
        BitConverter.TryWriteBytes(file.AsSpan(26), (short)1);
        BitConverter.TryWriteBytes(file.AsSpan(28), (short)8);
        BitConverter.TryWriteBytes(file.AsSpan(34), stride * height);
        BitConverter.TryWriteBytes(file.AsSpan(46), 256);
        for (int i = 0; i < 256; i++)
            file[54 + i * 4] = file[55 + i * 4] = file[56 + i * 4] = (byte)i;
        for (int y = 0; y < height; y++)
        {
            int from = y * width, to = offset + y * stride;
            for (int x = 0; x < width; x++) file[to + x] = (byte)grayPixels[from + x];
        }
        return file;
    }

    private static float Luma(float[][] planes, int index) =>
        .114f * planes[0][index] + .587f * planes[1][index] + .299f * planes[2][index];

    private static float[] SlideRows(float[] source, int width, int height, int radius, int mode)
    {
        var result = new float[source.Length];
        var line = new float[width];
        var done = new float[width];
        var scratch = new float[3 * (width + 2 * radius)];
        for (int y = 0; y < height; y++)
        {
            Array.Copy(source, y * width, line, 0, width);
            Window(line, done, width, radius, mode, scratch);
            Array.Copy(done, 0, result, y * width, width);
        }
        return result;
    }

    // Runs a window along rows and then columns. mode: +1 keeps the largest value, -1 the smallest, 0 averages.
    private static float[] Slide(float[] source, int width, int height, int radius, int mode)
    {
        var rows = SlideRows(source, width, height, radius, mode);
        var result = new float[source.Length];
        var line = new float[height];
        var done = new float[height];
        var scratch = new float[3 * (height + 2 * radius)];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++) line[y] = rows[y * width + x];
            Window(line, done, height, radius, mode, scratch);
            for (int y = 0; y < height; y++) result[y * width + x] = done[y];
        }
        return result;
    }

    private static void Window(float[] line, float[] done, int length, int radius, int mode, float[] scratch)
    {
        if (mode == 0)
        {
            // Average with a running sum
            double sum = 0;
            int first = 0, last = -1;
            for (int i = 0; i < length; i++)
            {
                int from = Math.Max(0, i - radius), to = Math.Min(length - 1, i + radius);
                while (last < to) sum += line[++last];
                while (first < from) sum -= line[first++];
                done[i] = (float)(sum / (to - from + 1));
            }
            return;
        }

        // Largest or smallest value in the window, in one pass forwards and one backwards over blocks of the
        // window size (van Herk / Gil-Werman), so a wide window costs the same as a narrow one.
        int size = 2 * radius + 1, padded = length + 2 * radius;
        int forward = padded, backward = 2 * padded;   // three parts of scratch: values, forward, backward
        for (int i = 0; i < padded; i++)
            scratch[i] = line[Math.Clamp(i - radius, 0, length - 1)];
        for (int i = 0; i < padded; i++)
        {
            float value = scratch[i];
            if (i % size != 0)
            {
                float before = scratch[forward + i - 1];
                if (mode > 0 ? before > value : before < value) value = before;
            }
            scratch[forward + i] = value;
        }
        for (int i = padded - 1; i >= 0; i--)
        {
            float value = scratch[i];
            if (i != padded - 1 && (i + 1) % size != 0)
            {
                float after = scratch[backward + i + 1];
                if (mode > 0 ? after > value : after < value) value = after;
            }
            scratch[backward + i] = value;
        }
        for (int i = 0; i < length; i++)
        {
            float a = scratch[backward + i], b = scratch[forward + i + 2 * radius];
            done[i] = mode > 0 ? Math.Max(a, b) : Math.Min(a, b);
        }
    }
}
