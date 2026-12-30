using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace ReceiptPoc.SampleGen;

public enum RunKind { Arabic, ArabicBold, Latin, LatinBold, ArabicDigits }

/// <summary>A piece of text drawn in one direction with one font.</summary>
public readonly record struct Run(string Text, RunKind Kind)
{
    public static Run Ar(string t) => new(t, RunKind.Arabic);
    public static Run ArB(string t) => new(t, RunKind.ArabicBold);
    public static Run Lat(string t) => new(t, RunKind.Latin);
    public static Run LatB(string t) => new(t, RunKind.LatinBold);
}

/// <summary>
/// Draws Arabic (shaped by HarfBuzz) and digit/Latin runs. Mixed-direction lines are built
/// from runs placed right-to-left by hand, so no bidi algorithm is needed: digit runs are
/// drawn unshaped in logical (left-to-right) order, which is how digits read in Arabic too.
/// </summary>
public sealed class TextKit : IDisposable
{
    private readonly SKTypeface _ar, _arBold, _lat;
    private readonly SKShaper _arShaper, _arBoldShaper;

    public TextKit(string fontsDir)
    {
        _ar = SKTypeface.FromFile(Path.Combine(fontsDir, "NotoNaskhArabic-Regular.ttf"))
              ?? throw new FileNotFoundException("Arabic font missing", fontsDir);
        _arBold = SKTypeface.FromFile(Path.Combine(fontsDir, "NotoNaskhArabic-Bold.ttf")) ?? _ar;
        _lat = SKTypeface.FromFile(Path.Combine(fontsDir, "NotoSans-Regular.ttf"))
               ?? throw new FileNotFoundException("Latin font missing", fontsDir);
        _arShaper = new SKShaper(_ar);
        _arBoldShaper = new SKShaper(_arBold);
    }

    private SKFont Font(RunKind k, float size) => k switch
    {
        RunKind.Arabic or RunKind.ArabicDigits => new SKFont(_ar, size),
        RunKind.ArabicBold => new SKFont(_arBold, size),
        RunKind.LatinBold => new SKFont(_lat, size) { Embolden = true },
        _ => new SKFont(_lat, size),
    };

    private SKShaper? Shaper(RunKind k) => k switch
    {
        RunKind.Arabic => _arShaper,
        RunKind.ArabicBold => _arBoldShaper,
        _ => null,
    };

    /// <summary>Arabic-Indic digit runs: each char from the Arabic font, or the Latin font if the Arabic one lacks it (e.g. '/').</summary>
    private IEnumerable<(string Ch, SKTypeface Face)> DigitChars(string text) =>
        text.Select(ch => (ch.ToString(), _ar.GetGlyph(ch) != 0 ? _ar : _lat));

    public float Width(Run r, float size)
    {
        if (r.Kind == RunKind.ArabicDigits)
            return DigitChars(r.Text).Sum(p => { using var f = new SKFont(p.Face, size); return f.MeasureText(p.Ch); });
        using var font = Font(r.Kind, size);
        var shaper = Shaper(r.Kind);
        return shaper is null ? font.MeasureText(r.Text) : shaper.Shape(r.Text, font).Width;
    }

    /// <summary>Draws the run with its left edge at x, baseline at y.</summary>
    public void DrawLeft(SKCanvas c, Run r, float x, float y, float size, SKColor color)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        if (r.Kind == RunKind.ArabicDigits)
        {
            foreach (var (ch, face) in DigitChars(r.Text))
            {
                using var f = new SKFont(face, size);
                c.DrawText(ch, x, y, SKTextAlign.Left, f, paint);
                x += f.MeasureText(ch);
            }
            return;
        }
        using var font = Font(r.Kind, size);
        var shaper = Shaper(r.Kind);
        if (shaper is null)
            c.DrawText(r.Text, x, y, SKTextAlign.Left, font, paint);
        else
            c.DrawShapedText(shaper, r.Text, x, y, SKTextAlign.Left, font, paint);
    }

    public void DrawRight(SKCanvas c, Run r, float xRight, float y, float size, SKColor color) =>
        DrawLeft(c, r, xRight - Width(r, size), y, size, color);

    public void DrawCentered(SKCanvas c, Run r, float xCenter, float y, float size, SKColor color) =>
        DrawLeft(c, r, xCenter - Width(r, size) / 2, y, size, color);

    /// <summary>Places runs right-to-left starting at xRight (Arabic reading order). Returns the left edge.</summary>
    public float RowRtl(SKCanvas c, float xRight, float y, float size, SKColor color, float gap, params Run[] runs)
    {
        var x = xRight;
        foreach (var r in runs)
        {
            DrawRight(c, r, x, y, size, color);
            x -= Width(r, size) + gap;
        }
        return x + gap;
    }

    public float RowWidth(float size, float gap, params Run[] runs) =>
        runs.Sum(r => Width(r, size)) + gap * Math.Max(0, runs.Length - 1);

    public void Dispose()
    {
        _arShaper.Dispose();
        _arBoldShaper.Dispose();
        _ar.Dispose();
        if (!ReferenceEquals(_arBold, _ar)) _arBold.Dispose();
        _lat.Dispose();
    }
}
