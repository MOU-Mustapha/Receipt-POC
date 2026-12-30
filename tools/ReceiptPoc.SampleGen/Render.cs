using SkiaSharp;

namespace ReceiptPoc.SampleGen;

/// <summary>Turns page specs into PNG/JPEG/PDF files.</summary>
public sealed class Render(Painter painter)
{
    public static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public SKBitmap Raster(PageSpec page, float dpi, int damageSeed)
    {
        var scale = dpi / 72f;
        var bmp = new SKBitmap((int)(Painter.W * scale), (int)(Painter.H * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Scale(scale);
        painter.Paint(c, page, damageSeed);
        return bmp;
    }

    /// <summary>Vector PDF: text stays text (embedded font), as an e-bill would be.</summary>
    public void VectorPdf(string path, IReadOnlyList<PageSpec> pages, int damageSeed)
    {
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream);
        foreach (var p in pages)
        {
            var c = doc.BeginPage(Painter.W, Painter.H);
            painter.Paint(c, p, damageSeed);
            doc.EndPage();
        }
        doc.Close();
    }

    /// <summary>Scanned PDF: every page is one raster image.</summary>
    public static void ImagePdf(string path, IReadOnlyList<SKBitmap> pages)
    {
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream);
        foreach (var bmp in pages)
        {
            var c = doc.BeginPage(Painter.W, Painter.H);
            using var img = SKImage.FromBitmap(bmp);
            c.DrawImage(img, new SKRect(0, 0, Painter.W, Painter.H), Smooth);
            doc.EndPage();
        }
        doc.Close();
    }

    public static void Save(SKBitmap bmp, string path, int jpegQuality = 92)
    {
        var fmt = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg,
            ".webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Png,
        };
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(fmt, fmt == SKEncodedImageFormat.Png ? 100 : jpegQuality);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }
}

/// <summary>Image degradations that imitate bad scans and phone photos.</summary>
public static class Degrade
{
    private static SKBitmap Blank(int w, int h, SKColor bg)
    {
        var b = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(b);
        c.Clear(bg);
        return b;
    }

    public static SKBitmap Blur(SKBitmap src, float sigma)
    {
        var dst = Blank(src.Width, src.Height, SKColors.White);
        using var c = new SKCanvas(dst);
        using var p = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma) };
        using var img = SKImage.FromBitmap(src);
        c.DrawImage(img, 0, 0, Render.Smooth, p);
        return dst;
    }

    /// <summary>Rotates around the centre; the canvas keeps its size, corners fill with paper white.</summary>
    public static SKBitmap Tilt(SKBitmap src, float degrees)
    {
        var dst = Blank(src.Width, src.Height, new SKColor(248, 248, 245));
        using var c = new SKCanvas(dst);
        c.RotateDegrees(degrees, src.Width / 2f, src.Height / 2f);
        var s = 0.92f; // shrink slightly so the corners are not cut off
        c.Scale(s, s, src.Width / 2f, src.Height / 2f);
        using var img = SKImage.FromBitmap(src);
        c.DrawImage(img, 0, 0, Render.Smooth);
        return dst;
    }

    public static SKBitmap Resize(SKBitmap src, float factor)
    {
        var dst = Blank(Math.Max(1, (int)(src.Width * factor)), Math.Max(1, (int)(src.Height * factor)), SKColors.White);
        using var c = new SKCanvas(dst);
        using var img = SKImage.FromBitmap(src);
        c.DrawImage(img, new SKRect(0, 0, dst.Width, dst.Height), Render.Smooth);
        return dst;
    }

    /// <summary>Round-trips through JPEG at the given quality (block artefacts).</summary>
    public static SKBitmap Jpeg(SKBitmap src, int quality)
    {
        using var img = SKImage.FromBitmap(src);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, quality);
        return SKBitmap.Decode(data);
    }

    /// <summary>
    /// Phone photo of the page lying on a desk: perspective, a darker background around the paper,
    /// uneven lighting, sensor grain and a little softness. <paramref name="strength"/> 0..1.
    /// </summary>
    public static SKBitmap Photo(SKBitmap src, Random rnd, float strength, int outWidth)
    {
        var outH = (int)(outWidth * 4f / 3f);
        var dst = Blank(outWidth, outH, new SKColor(92, 78, 64)); // desk
        using var c = new SKCanvas(dst);

        float J(float max) => (float)(rnd.NextDouble() * 2 - 1) * max * strength;
        var mx = outWidth * 0.07f;
        var my = outH * 0.05f;
        // paper corners: TL, TR, BR, BL (keystone: top narrower, as when shooting from below the page)
        var quad = new[]
        {
            new SKPoint(mx + outWidth * 0.05f * strength + J(20), my + J(20)),
            new SKPoint(outWidth - mx - outWidth * 0.05f * strength + J(20), my + J(20)),
            new SKPoint(outWidth - mx * 0.6f + J(14), outH - my + J(18)),
            new SKPoint(mx * 0.6f + J(14), outH - my + J(18)),
        };
        var m = Homography.RectToQuad(src.Width, src.Height, quad);

        // soft shadow under the paper
        using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 90), ImageFilter = SKImageFilter.CreateBlur(14, 14) })
        using (var path = new SKPath())
        {
            path.MoveTo(quad[0].X + 8, quad[0].Y + 10);
            for (var i = 1; i < 4; i++) path.LineTo(quad[i].X + 8, quad[i].Y + 10);
            path.Close();
            c.DrawPath(path, shadow);
        }

        using (var img = SKImage.FromBitmap(src))
        {
            c.Save();
            c.SetMatrix(m);
            c.DrawImage(img, 0, 0, Render.Smooth);
            c.Restore();
        }

        // uneven light: bright spot plus a darker side
        using (var light = new SKPaint
        {
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(outWidth * (0.3f + (float)rnd.NextDouble() * 0.4f), outH * 0.3f),
                outWidth * 1.1f,
                [new SKColor(255, 250, 235, 0), new SKColor(40, 30, 20, (byte)(110 * strength))],
                SKShaderTileMode.Clamp),
        })
            c.DrawRect(0, 0, outWidth, outH, light);

        // grain
        using (var grain = new SKPaint
        {
            Shader = SKShader.CreatePerlinNoiseFractalNoise(0.9f, 0.9f, 2, rnd.Next(1000)),
            BlendMode = SKBlendMode.Overlay,
            Color = new SKColor(255, 255, 255, (byte)(70 * strength + 20)),
        })
            c.DrawRect(0, 0, outWidth, outH, grain);

        c.Flush();
        var soft = Blur(dst, 0.6f + 1.4f * strength);
        dst.Dispose();
        return soft;
    }
}

public static class Homography
{
    /// <summary>Matrix that maps the rectangle (0,0,w,h) onto the quad TL, TR, BR, BL (Heckbert's square-to-quad).</summary>
    public static SKMatrix RectToQuad(float w, float h, SKPoint[] q)
    {
        float x0 = q[0].X, y0 = q[0].Y, x1 = q[1].X, y1 = q[1].Y, x2 = q[2].X, y2 = q[2].Y, x3 = q[3].X, y3 = q[3].Y;
        float dx1 = x1 - x2, dx2 = x3 - x2, dx3 = x0 - x1 + x2 - x3;
        float dy1 = y1 - y2, dy2 = y3 - y2, dy3 = y0 - y1 + y2 - y3;
        var den = dx1 * dy2 - dx2 * dy1;
        var g = (dx3 * dy2 - dx2 * dy3) / den;
        var hh = (dx1 * dy3 - dx3 * dy1) / den;
        var sq = new SKMatrix
        {
            ScaleX = x1 - x0 + g * x1, SkewX = x3 - x0 + hh * x3, TransX = x0,
            SkewY = y1 - y0 + g * y1, ScaleY = y3 - y0 + hh * y3, TransY = y0,
            Persp0 = g, Persp1 = hh, Persp2 = 1,
        };
        return sq.PreConcat(SKMatrix.CreateScale(1f / w, 1f / h));
    }
}
