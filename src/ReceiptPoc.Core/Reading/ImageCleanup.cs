using OpenCvSharp;
using SkiaSharp;

namespace ReceiptPoc.Core.Reading;

/// <summary>Greyscale, contrast stretch, deskew. The original stays untouched (QR decoders sometimes do better on it).</summary>
public static class ImageCleanup
{
    public static SKBitmap Clean(SKBitmap src)
    {
        var w = src.Width;
        var h = src.Height;
        var gray = FlattenLighting(ToGray(src), w, h);
        Stretch(gray);

        var angle = EstimateTilt(gray, w, h);
        using var flat = FromGray(gray, w, h);
        if (Math.Abs(angle) < 0.3) return flat.Copy();

        var dst = new SKBitmap(w, h, flat.ColorType, SKAlphaType.Opaque);
        using var c = new SKCanvas(dst);
        c.Clear(SKColors.White);
        c.RotateDegrees((float)-angle, w / 2f, h / 2f);
        c.DrawBitmap(flat, 0, 0);
        return dst;
    }

    public static byte[] ToGray(SKBitmap src)
    {
        var w = src.Width;
        var h = src.Height;
        var g = new byte[w * h];
        var bgr = src.ColorType == SKColorType.Bgra8888;
        var px = src.GetPixelSpan();
        var bpp = src.BytesPerPixel;
        if (src.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
        {
            using var conv = src.Copy(SKColorType.Rgba8888);
            return ToGray(conv);
        }
        for (var y = 0; y < h; y++)
        {
            var row = y * src.RowBytes;
            for (var x = 0; x < w; x++)
            {
                var i = row + x * bpp;
                int r = bgr ? px[i + 2] : px[i];
                int b = bgr ? px[i] : px[i + 2];
                g[y * w + x] = (byte)((r * 299 + px[i + 1] * 587 + b * 114) / 1000);
            }
        }
        return g;
    }

    /// <summary>
    /// Evens out shadows and uneven light (phone photos): the image is divided by a heavily blurred copy of itself,
    /// so paper becomes white wherever it is lit and ink stays dark.
    /// </summary>
    private static byte[] FlattenLighting(byte[] gray, int w, int h)
    {
        try
        {
            using var src = Mat.FromPixelData(h, w, MatType.CV_8UC1, gray);
            using var background = new Mat();
            var sigma = Math.Max(8, w / 40.0);
            Cv2.GaussianBlur(src, background, new Size(0, 0), sigma);
            using var flat = new Mat();
            Cv2.Divide(src, background, flat, 255);
            var result = new byte[gray.Length];
            flat.GetArray(out byte[] data);
            Buffer.BlockCopy(data, 0, result, 0, result.Length);
            return result;
        }
        catch
        {
            return gray; // never fail a read because of an optional enhancement
        }
    }

    /// <summary>Linear stretch between the 1st and 99th percentile.</summary>
    private static void Stretch(byte[] g)
    {
        var hist = new int[256];
        foreach (var v in g) hist[v]++;
        int lo = 0, hi = 255, acc = 0;
        var cut = g.Length / 100;
        for (var i = 0; i < 256; i++) { acc += hist[i]; if (acc > cut) { lo = i; break; } }
        acc = 0;
        for (var i = 255; i >= 0; i--) { acc += hist[i]; if (acc > cut) { hi = i; break; } }
        if (hi - lo < 20) return;
        for (var i = 0; i < g.Length; i++)
            g[i] = (byte)Math.Clamp((g[i] - lo) * 255 / (hi - lo), 0, 255);
    }

    public static SKBitmap FromGray(byte[] g, int w, int h)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var px = bmp.GetPixelSpan();
        for (var i = 0; i < g.Length; i++)
        {
            var o = i * 4;
            px[o] = px[o + 1] = px[o + 2] = g[i];
            px[o + 3] = 255;
        }
        return bmp;
    }

    /// <summary>
    /// Projection-profile deskew on a ~700 px wide copy: the tilt (clockwise degrees) whose horizontal
    /// projection of dark pixels is sharpest. Returns 0 when no tilt clearly beats the untilted page.
    /// </summary>
    private static double EstimateTilt(byte[] g, int w, int h)
    {
        var step = Math.Max(1, w / 700);
        var sw = w / step;
        var sh = h / step;
        var dark = new List<(int x, int y)>();
        long sum = 0;
        for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++) sum += g[y * step * w + x * step];
        var thr = (int)(sum / ((long)sw * sh)) - 40;
        for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++)
                if (g[y * step * w + x * step] < thr) dark.Add((x, y));
        if (dark.Count < 200) return 0;

        double Score(double deg)
        {
            var a = deg * Math.PI / 180;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            var bins = new int[sh + sw + 2];
            var off = sw;
            foreach (var (x, y) in dark)
            {
                var b = (int)Math.Round(y * cos - x * sin) + off;
                if (b >= 0 && b < bins.Length) bins[b]++;
            }
            double s = 0;
            foreach (var c in bins) s += (double)c * c;
            return s;
        }

        var best = 0.0;
        var bestScore = Score(0);
        var zero = bestScore;
        for (var d = -12.0; d <= 12.0; d += 1.0)
        {
            var s = Score(d);
            if (s > bestScore) { bestScore = s; best = d; }
        }
        for (var d = best - 0.8; d <= best + 0.8; d += 0.2)
        {
            var s = Score(d);
            if (s > bestScore) { bestScore = s; best = d; }
        }
        return bestScore > zero * 1.03 ? best : 0;
    }
}
