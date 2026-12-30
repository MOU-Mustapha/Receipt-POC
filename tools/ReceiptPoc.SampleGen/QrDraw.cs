using QRCoder;
using SkiaSharp;

namespace ReceiptPoc.SampleGen;

public static class QrDraw
{
    /// <summary>Draws a QR code (with its quiet zone) into the square at (x, y) of the given size.</summary>
    public static void Draw(SKCanvas c, QrSpec qr, float x, float y, float size, int damageSeed)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(qr.Content, QRCodeGenerator.ECCLevel.M,
            forceUtf8: true, utf8BOM: false, eciMode: QRCodeGenerator.EciMode.Utf8);
        var m = data.ModuleMatrix;
        var n = m.Count;
        var cell = size / n;

        using var white = new SKPaint { Color = SKColors.White };
        using var black = new SKPaint { Color = SKColors.Black, IsAntialias = false };
        c.DrawRect(x, y, size, size, white);
        for (var r = 0; r < n; r++)
            for (var col = 0; col < n; col++)
                if (m[r][col])
                    c.DrawRect(x + col * cell, y + r * cell, cell + 0.02f, cell + 0.02f, black);

        if (qr.Damaged) Damage(c, x, y, size, n, cell, damageSeed);
    }

    /// <summary>
    /// Destroys the data area (well past ECC level M's ~15%) while keeping the three finder
    /// patterns, so a detector still sees "a QR code" but cannot decode it: an ink stain plus
    /// a torn, smudged strip through the middle.
    /// </summary>
    private static void Damage(SKCanvas c, float x, float y, float size, int n, float cell, int seed)
    {
        var rnd = new Random(seed);
        const int quiet = 4;
        var finder = 8 * cell; // 7 modules + separator
        var inner = new SKRect(x + (quiet * cell) + finder, y + (quiet * cell) + finder * 0.4f,
                               x + size - quiet * cell, y + size - quiet * cell);

        using var ink = new SKPaint { Color = new SKColor(25, 25, 40), IsAntialias = true };
        using var paper = new SKPaint { Color = new SKColor(250, 250, 246), IsAntialias = true };
        using var smudge = new SKPaint { Color = new SKColor(120, 120, 130, 210), IsAntialias = true };

        // big stain
        c.DrawOval(inner.MidX - inner.Width * 0.05f, inner.MidY, inner.Width * 0.34f, inner.Height * 0.28f, ink);
        // torn white strip across the middle
        c.Save();
        c.RotateDegrees(-12 + rnd.Next(24), inner.MidX, inner.MidY);
        c.DrawRect(inner.Left - cell * 6, inner.MidY - cell * 3.5f, inner.Width + cell * 12, cell * 6, paper);
        c.Restore();
        // scattered smudges
        for (var i = 0; i < 16; i++)
        {
            // central 70% only, so the corner finder patterns stay intact
            var cx = inner.Left + inner.Width * (0.15f + 0.7f * (float)rnd.NextDouble());
            var cy = inner.Top + inner.Height * (0.15f + 0.7f * (float)rnd.NextDouble());
            c.DrawCircle(cx, cy, cell * (1.5f + (float)rnd.NextDouble() * 2.5f), i % 2 == 0 ? smudge : paper);
        }
    }
}
