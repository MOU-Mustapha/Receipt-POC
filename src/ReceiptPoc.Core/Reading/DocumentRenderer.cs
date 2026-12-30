using PDFtoImage;
using ReceiptPoc.Core.Config;
using SkiaSharp;

namespace ReceiptPoc.Core.Reading;

/// <summary>Turns a PDF (every page up to the limit, at the configured DPI) or a photo into normalised bitmaps.</summary>
public sealed class DocumentRenderer(ReceiptOptions o)
{
    public List<SKBitmap> Render(byte[] bytes, FileKind kind, CancellationToken ct)
    {
        var pages = new List<SKBitmap>();
        try
        {
            if (kind == FileKind.Pdf)
            {
                using var ms = new MemoryStream(bytes);
                var count = Math.Min(Conversion.GetPageCount(ms, leaveOpen: true), o.MaxPdfPages);
                for (var i = 0; i < count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    ms.Position = 0;
                    var bmp = Conversion.ToImage(ms, i, leaveOpen: true, options: new RenderOptions(Dpi: o.RenderDpi, BackgroundColor: SKColors.White));
                    pages.Add(Cap(bmp));
                }
            }
            else
            {
                pages.Add(Cap(DecodeUpright(bytes)));
            }
            return pages;
        }
        catch
        {
            pages.ForEach(p => p.Dispose());
            throw;
        }
    }

    /// <summary>Decodes a photo and applies its EXIF rotation (SKBitmap.Decode ignores it).</summary>
    private static SKBitmap DecodeUpright(byte[] bytes)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(bytes)) ?? throw new InvalidDataException("The image cannot be decoded.");
        var origin = codec.EncodedOrigin;
        var bmp = SKBitmap.Decode(codec) ?? throw new InvalidDataException("The image cannot be decoded.");
        var deg = origin switch
        {
            SKEncodedOrigin.RightTop => 90,
            SKEncodedOrigin.BottomRight => 180,
            SKEncodedOrigin.LeftBottom => 270,
            _ => 0,
        };
        if (deg == 0) return bmp;

        var swap = deg != 180;
        var dst = new SKBitmap(swap ? bmp.Height : bmp.Width, swap ? bmp.Width : bmp.Height, bmp.ColorType, bmp.AlphaType);
        using (var c = new SKCanvas(dst))
        {
            c.Translate(dst.Width / 2f, dst.Height / 2f);
            c.RotateDegrees(deg);
            c.Translate(-bmp.Width / 2f, -bmp.Height / 2f);
            c.DrawBitmap(bmp, 0, 0);
        }
        bmp.Dispose();
        return dst;
    }

    private SKBitmap Cap(SKBitmap src)
    {
        var longSide = Math.Max(src.Width, src.Height);
        if (longSide <= o.MaxLongSidePx) return src;
        var f = (double)o.MaxLongSidePx / longSide;
        var dst = src.Resize(new SKImageInfo((int)(src.Width * f), (int)(src.Height * f), src.ColorType, src.AlphaType),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        src.Dispose();
        return dst;
    }
}
