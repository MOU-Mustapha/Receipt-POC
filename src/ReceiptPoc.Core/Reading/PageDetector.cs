using OpenCvSharp;
using SkiaSharp;

namespace ReceiptPoc.Core.Reading;

/// <summary>
/// Finds the paper sheet in a phone photo (largest bright four-cornered shape) and flattens it
/// (perspective correction). Returns null when no convincing page is found, so scans and clean PDFs are untouched.
/// </summary>
public static class PageDetector
{
    public static SKBitmap? Flatten(SKBitmap src)
    {
        try
        {
            var gray = ImageCleanup.ToGray(src);
            using var full = Mat.FromPixelData(src.Height, src.Width, MatType.CV_8UC1, gray);
            var scale = 900.0 / Math.Max(src.Width, src.Height);
            if (scale >= 1) scale = 1;
            using var small = new Mat();
            Cv2.Resize(full, small, new Size(), scale, scale, InterpolationFlags.Area);
            using var blur = new Mat();
            Cv2.GaussianBlur(small, blur, new Size(7, 7), 0);
            using var bin = new Mat();
            Cv2.Threshold(blur, bin, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);
            using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(9, 9));
            Cv2.MorphologyEx(bin, bin, MorphTypes.Close, kernel);
            Cv2.FindContours(bin, out var contours, out _, RetrievalModes.External, ContourApproximationModes.ApproxSimple);

            var imgArea = (double)small.Width * small.Height;
            Point[]? best = null;
            var bestArea = 0.0;
            foreach (var c in contours)
            {
                var area = Cv2.ContourArea(c);
                if (area < imgArea * 0.30 || area > imgArea * 0.97 || area <= bestArea) continue;
                var hull = Cv2.ConvexHull(c);
                var quad = Cv2.ApproxPolyDP(hull, 0.02 * Cv2.ArcLength(hull, true), true);
                if (quad.Length != 4) continue;
                best = quad; bestArea = area;
            }
            if (best == null) return null;

            var pts = best.Select(p => new Point2f((float)(p.X / scale), (float)(p.Y / scale))).ToArray();
            var s = pts.Select(p => p.X + p.Y).ToArray();
            var d = pts.Select(p => p.X - p.Y).ToArray();
            var tl = pts[Array.IndexOf(s, s.Min())];
            var br = pts[Array.IndexOf(s, s.Max())];
            var tr = pts[Array.IndexOf(d, d.Max())];
            var bl = pts[Array.IndexOf(d, d.Min())];

            double Dist(Point2f a, Point2f b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            var w = (int)Math.Max(Dist(tl, tr), Dist(bl, br));
            var h = (int)Math.Max(Dist(tl, bl), Dist(tr, br));
            if (w < 300 || h < 300) return null;
            var ratio = (double)Math.Max(w, h) / Math.Min(w, h);
            if (ratio > 2.2) return null;

            using var colour = src.ColorType == SKColorType.Bgra8888 || src.ColorType == SKColorType.Rgba8888 ? src.Copy() : src.Copy(SKColorType.Rgba8888);
            using var srcMat = Mat.FromPixelData(colour.Height, colour.Width, MatType.CV_8UC4, colour.GetPixels(), colour.RowBytes);
            using var m = Cv2.GetPerspectiveTransform(new[] { tl, tr, br, bl },
                new[] { new Point2f(0, 0), new Point2f(w, 0), new Point2f(w, h), new Point2f(0, h) });
            using var warped = new Mat();
            Cv2.WarpPerspective(srcMat, warped, m, new Size(w, h), InterpolationFlags.Cubic, BorderTypes.Replicate);

            var bmp = new SKBitmap(w, h, colour.ColorType, SKAlphaType.Opaque);
            warped.GetArray(out Vec4b[] data);
            var span = bmp.GetPixelSpan();
            for (var i = 0; i < data.Length; i++)
            {
                span[i * 4] = data[i].Item0; span[i * 4 + 1] = data[i].Item1;
                span[i * 4 + 2] = data[i].Item2; span[i * 4 + 3] = 255;
            }
            return bmp;
        }
        catch
        {
            return null; // optional enhancement, never fail a read
        }
    }
}
