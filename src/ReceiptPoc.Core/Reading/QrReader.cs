using OpenCvSharp;
using SkiaSharp;
using ZXing;
using ZXing.Common;
using ZXing.SkiaSharp;

namespace ReceiptPoc.Core.Reading;

public sealed record QrScan(List<string> Texts, bool DetectedButUnreadable);

/// <summary>
/// Finds and decodes every QR code on a page. Passes, in order: original, cleaned, 2x upscale of the cleaned image
/// (ZXing.Net), then OpenCV's QR detector/decoder, which handles damaged codes better and also tells
/// "a QR code is there but cannot be decoded" from "no QR code".
/// </summary>
public sealed class QrReader
{
    private static BarcodeReader NewZxing() => new()
    {
        AutoRotate = true,
        Options = new DecodingOptions
        {
            TryHarder = true,
            TryInverted = true,
            PossibleFormats = [BarcodeFormat.QR_CODE],
        },
    };

    /// <summary>
    /// <paramref name="enough"/> is asked after every pass with all texts found so far on this page; true stops the passes
    /// (the caller already has a valid number, so more decoding would only cost time).
    /// </summary>
    public QrScan Read(SKBitmap original, SKBitmap cleaned, Func<IReadOnlyList<string>, bool> enough, CancellationToken ct)
    {
        var texts = new List<string>();
        void Add(IEnumerable<string?> found)
        {
            foreach (var t in found)
                if (!string.IsNullOrEmpty(t) && !texts.Contains(t)) texts.Add(t);
        }

        var reader = NewZxing();

        Add(Zxing(reader, original));
        if (enough(texts)) return new(texts, false);
        ct.ThrowIfCancellationRequested();

        Add(Zxing(reader, cleaned));
        if (enough(texts)) return new(texts, false);
        ct.ThrowIfCancellationRequested();

        if (Math.Max(cleaned.Width, cleaned.Height) < 2500)
        {
            using var up = cleaned.Resize(new SKImageInfo(cleaned.Width * 2, cleaned.Height * 2, cleaned.ColorType, cleaned.AlphaType),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            Add(Zxing(reader, up));
            if (enough(texts)) return new(texts, false);
            ct.ThrowIfCancellationRequested();
        }

        // Small code on a busy page (a photo of a whole bill): scan overlapping tiles, so the code fills more of the view.
        if (texts.Count == 0)
        {
            Add(LocateAndDecode(reader, original, ct));
            if (enough(texts)) return new(texts, false);
        }
        if (texts.Count == 0)
        {
            Add(Tiles(original, ct));
            if (enough(texts)) return new(texts, false);
        }

        var detected = OpenCv(cleaned, out var cvText);
        if (cvText is not null) Add([cvText]);
        return new(texts, detected && texts.Count == 0);
    }

    /// <summary>
    /// A small code on a busy page (a photo of a whole bill, in any orientation): OpenCV finds where the code is
    /// (on a 2x enlarged copy), then a padded crop around it is decoded at a few sizes. The generous padding matters:
    /// a tight crop cuts the quiet zone and fails more often.
    /// </summary>
    private static List<string> LocateAndDecode(BarcodeReader reader, SKBitmap page, CancellationToken ct)
    {
        var found = new List<string>();
        try
        {
            var longSide = Math.Max(page.Width, page.Height);
            var scale = longSide >= 2500 ? 1.0 : 2.0;
            var gray = ImageCleanup.ToGray(page);
            using var mat = Mat.FromPixelData(page.Height, page.Width, MatType.CV_8UC1, gray);
            using var big = new Mat();
            Cv2.Resize(mat, big, new OpenCvSharp.Size(), scale, scale, InterpolationFlags.Cubic);
            using var det = new QRCodeDetector();
            if (!det.Detect(big, out var pts) || pts.Length != 4) return found;

            float minX = pts.Min(p => p.X) / (float)scale, maxX = pts.Max(p => p.X) / (float)scale;
            float minY = pts.Min(p => p.Y) / (float)scale, maxY = pts.Max(p => p.Y) / (float)scale;
            foreach (var padFactor in new[] { 0.3f, 0.6f, 1.0f, 1.5f })
                foreach (var up in new[] { 1, 2, 3 })
                {
                    ct.ThrowIfCancellationRequested();
                    var pad = Math.Max(maxX - minX, maxY - minY) * padFactor;
                    var r = new SKRectI((int)Math.Max(0, minX - pad), (int)Math.Max(0, minY - pad),
                                        (int)Math.Min(page.Width, maxX + pad), (int)Math.Min(page.Height, maxY + pad));
                    if (r.Width < 20 || r.Height < 20) continue;
                    using var crop = new SKBitmap(r.Width * up, r.Height * up, page.ColorType, page.AlphaType);
                    using (var c = new SKCanvas(crop))
                        c.DrawBitmap(page, r, new SKRect(0, 0, crop.Width, crop.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
                    foreach (var t in Zxing(reader, crop))
                        if (!string.IsNullOrEmpty(t) && !found.Contains(t)) found.Add(t);
                    if (found.Count == 0 && OpenCv(crop, out var cv) is var _ && cv is not null) found.Add(cv);
                    if (found.Count > 0) return found;
                }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* optional pass: never fail a read because of it */ }
        return found;
    }

    /// <summary>
    /// Decodes overlapping tiles (two thirds of the short side, half overlap) at normal size. Kept cheap on purpose:
    /// it runs on every page without a QR code (no inversion, one scale), so a page with nothing to find stays fast.
    /// </summary>
    private static List<string> Tiles(SKBitmap page, CancellationToken ct)
    {
        var reader = new BarcodeReader
        {
            AutoRotate = true,
            Options = new DecodingOptions { TryHarder = true, PossibleFormats = [BarcodeFormat.QR_CODE] },
        };
        var found = new List<string>();
        var tile = Math.Max(400, Math.Min(page.Width, page.Height) * 2 / 3);
        var step = tile / 2;
        for (var y = 0; y < page.Height; y += step)
            for (var x = 0; x < page.Width; x += step)
            {
                ct.ThrowIfCancellationRequested();
                var r = new SKRectI(x, y, Math.Min(x + tile, page.Width), Math.Min(y + tile, page.Height));
                if (r.Width < 150 || r.Height < 150) continue;
                using var crop = new SKBitmap(r.Width, r.Height, page.ColorType, page.AlphaType);
                using (var c = new SKCanvas(crop))
                    c.DrawBitmap(page, r, new SKRect(0, 0, crop.Width, crop.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
                foreach (var t in Zxing(reader, crop))
                    if (!string.IsNullOrEmpty(t) && !found.Contains(t)) found.Add(t);
                if (found.Count > 0) return found;
            }
        return found;
    }

    private static IEnumerable<string?> Zxing(BarcodeReader reader, SKBitmap bmp)
    {
        try { return reader.DecodeMultiple(bmp)?.Select(r => r.Text).ToList() ?? []; }
        catch { return []; }
    }

    private static bool OpenCv(SKBitmap bmp, out string? text)
    {
        text = null;
        try
        {
            var gray = ImageCleanup.ToGray(bmp);
            using var mat = Mat.FromPixelData(bmp.Height, bmp.Width, MatType.CV_8UC1, gray);
            using var det = new QRCodeDetector();
            var s = det.DetectAndDecode(mat, out var points);
            if (!string.IsNullOrEmpty(s)) text = s;
            return points is { Length: > 0 };
        }
        catch
        {
            return false;
        }
    }
}
