using System.Diagnostics;
using ReceiptPoc.Core.Config;
using ReceiptPoc.Core.Model;
using SkiaSharp;

namespace ReceiptPoc.Core.Reading;

public sealed record ReceiptReadResult(
    string? QrContent,
    string? NationalId,
    NationalIdStatus Status,
    ReadReason Reason,
    long DurationMs,
    IReadOnlyList<string> Candidates,
    int PageCount,
    long QrMs,
    long OcrMs,
    string? Detail = null);

/// <summary>
/// Runs the pipeline: render → clean up → QR → (only if the QR gave no number) OCR → validate.
/// An empty number is always better than a wrong one: any doubt ends as "no number" with a reason.
/// </summary>
public sealed class ReceiptReader(
    ReceiptOptions options,
    DocumentRenderer renderer,
    QrReader qr,
    OcrReader ocr,
    NationalIdExtractor extractor)
{
    /// <summary>Reads with the time limit applied; past it the result is "no number", reason TimedOut.</summary>
    public async Task<ReceiptReadResult> ReadAsync(byte[] bytes, TimeSpan? limitOverride = null)
    {
        var limit = limitOverride ?? TimeSpan.FromSeconds(options.TimeLimitSeconds);
        var sw = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(limit);
        try
        {
            return await Task.Run(() => ReadCore(bytes, sw, cts.Token), cts.Token).WaitAsync(limit);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            cts.Cancel();
            return None(ReadReason.TimedOut, null, sw, [], 0, 0, 0, $"Over the {limit.TotalSeconds:0.##} s limit.");
        }
    }

    private ReceiptReadResult ReadCore(byte[] bytes, Stopwatch sw, CancellationToken ct)
    {
        var pages = new List<SKBitmap>();
        var cleaned = new List<SKBitmap>();
        var candidates = new List<string>();
        long qrMs = 0, ocrMs = 0;
        try
        {
            var kind = ReceiptFileRules.Sniff(bytes);
            pages = renderer.Render(bytes, kind, ct);

            // ---- QR (every code on every page) ----
            var qrSw = Stopwatch.StartNew();
            var qrTexts = new List<string>();
            var unreadable = false;
            var qrValid = new List<(string Number, string Text)>();
            bool Resolve(IEnumerable<string> texts)
            {
                qrValid.Clear();
                foreach (var t in texts)
                    foreach (var n in extractor.FromQr(t).Valid)
                        if (!qrValid.Any(v => v.Number == n)) qrValid.Add((n, t));
                return qrValid.Count > 0;
            }

            for (var pi = 0; pi < pages.Count; pi++)
            {
                ct.ThrowIfCancellationRequested();
                var flat = PageDetector.Flatten(pages[pi]);
                if (flat != null) { pages[pi].Dispose(); pages[pi] = flat; }
                var page = pages[pi];
                var clean = ImageCleanup.Clean(page);
                cleaned.Add(clean);
                var scan = qr.Read(page, clean, found => Resolve(qrTexts.Concat(found)), ct);
                foreach (var t in scan.Texts) if (!qrTexts.Contains(t)) qrTexts.Add(t);
                unreadable |= scan.DetectedButUnreadable;
                if (Resolve(qrTexts)) break;
            }
            qrMs = qrSw.ElapsedMilliseconds;
            Resolve(qrTexts);
            foreach (var t in qrTexts) candidates.Add("qr-text: " + t.Replace('\n', ' '));
            foreach (var v in qrValid) candidates.Add("qr: " + v.Number);

            if (qrValid.Count > 1)
                return None(ReadReason.SeveralCandidates, qrTexts.FirstOrDefault(), sw, candidates, pages.Count, qrMs, 0);
            if (qrValid.Count == 1)
                return Found(qrValid[0].Number, qrValid[0].Text, NationalIdStatus.ReadFromQr, sw, candidates, pages.Count, qrMs, 0);

            // ---- OCR switched off (test): the QR is the only source ----
            if (!options.OcrEnabled)
            {
                var qrOnlyReason = qrTexts.Count > 0 ? ReadReason.QrWithoutNumber
                    : unreadable ? ReadReason.QrUnreadable
                    : ReadReason.NoQrAndNoTextMatch;
                return None(qrOnlyReason, qrTexts.FirstOrDefault(), sw, candidates, pages.Count, qrMs, 0, "OCR is disabled (Receipt:OcrEnabled = false).");
            }

            // ---- OCR: only when the QR gave no number ----
            var ocrSw = Stopwatch.StartNew();
            var textValid = new List<string>();
            var textInvalid = new List<string>();
            var unreadableLabelled = 0;
            var foundOnPages = new List<int>();
            for (var p = 0; p < cleaned.Count; p++)
            {
                ct.ThrowIfCancellationRequested();
                using var ocrImage = ScaleForOcr(cleaned[p]);
                var ex = extractor.FromText(ocr.Read(ocrImage, ct));
                unreadableLabelled += ex.Unreadable;
                if (ex.Valid.Count > 0) foundOnPages.Add(p);
                foreach (var n in ex.Valid) if (!textValid.Contains(n)) textValid.Add(n);
                foreach (var n in ex.Invalid) if (!textInvalid.Contains(n)) textInvalid.Add(n);
            }
            ocrMs = ocrSw.ElapsedMilliseconds;
            foreach (var n in textValid) candidates.Add("text: " + n);
            foreach (var n in textInvalid) candidates.Add("text-invalid: " + n);

            var qrContent = qrTexts.FirstOrDefault();
            // A label with no readable value means something is printed that we could not read: a number found
            // elsewhere may not be the only one, so it is doubtful.
            if (textValid.Count > 1 || (textValid.Count == 1 && unreadableLabelled > 0))
            {
                if (unreadableLabelled > 0) candidates.Add($"text-unreadable-labels: {unreadableLabelled}");
                return None(ReadReason.SeveralCandidates, qrContent, sw, candidates, pages.Count, qrMs, ocrMs);
            }
            if (textValid.Count == 1)
            {
                // Without a check digit, one wrong digit still looks like a valid number. So a number read from print
                // is accepted only when a second read (the same cleaned page at another scale) gives the same number.
                foreach (var p in foundOnPages)
                {
                    ct.ThrowIfCancellationRequested();
                    using var firstImage = ScaleForOcr(cleaned[p]);
                    using var secondImage = Resize(firstImage, 1.3);
                    var again = extractor.FromText(ocr.Read(secondImage, ct));
                    if (again.Valid.Count != 1 || again.Valid[0] != textValid[0])
                    {
                        candidates.Add("second-read: " + (again.Valid.Count == 0 ? "no number" : string.Join(",", again.Valid)));
                        ocrMs = ocrSw.ElapsedMilliseconds;
                        return None(ReadReason.TextMatchFailedValidation, qrContent, sw, candidates, pages.Count, qrMs, ocrMs,
                            "The second read did not confirm the number.");
                    }
                }
                ocrMs = ocrSw.ElapsedMilliseconds;
                // ASSUMPTION: an unreadable QR counts as "no QR" for the status (3).
                var status = qrTexts.Count > 0 ? NationalIdStatus.ReadFromTextQrWithoutNumber : NationalIdStatus.ReadFromTextNoQr;
                return Found(textValid[0], qrContent, status, sw, candidates, pages.Count, qrMs, ocrMs);
            }
            if (textInvalid.Count > 0)
                return None(ReadReason.TextMatchFailedValidation, qrContent, sw, candidates, pages.Count, qrMs, ocrMs);

            var reason = qrTexts.Count > 0 ? ReadReason.QrWithoutNumber
                : unreadable ? ReadReason.QrUnreadable
                : ReadReason.NoQrAndNoTextMatch;
            return None(reason, qrContent, sw, candidates, pages.Count, qrMs, ocrMs);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            return None(ReadReason.ReadError, null, sw, candidates, pages.Count, qrMs, ocrMs, e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            pages.ForEach(p => p.Dispose());
            cleaned.ForEach(p => p.Dispose());
        }
    }

    /// <summary>Tesseract reads best near 300 DPI: small pages (low-resolution scans, phone photos) are scaled up to about 3300 px on the long side.</summary>
    private static SKBitmap ScaleForOcr(SKBitmap src)
    {
        var longSide = Math.Max(src.Width, src.Height);
        return longSide >= 2800 ? src.Copy() : Resize(src, Math.Min(3300.0 / longSide, 3.0));
    }

    private static SKBitmap Resize(SKBitmap src, double factor) =>
        src.Resize(new SKImageInfo((int)(src.Width * factor), (int)(src.Height * factor), src.ColorType, src.AlphaType),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

    private static ReceiptReadResult Found(string number, string? qrContent, NationalIdStatus status, Stopwatch sw,
        List<string> candidates, int pageCount, long qrMs, long ocrMs) =>
        new(qrContent, number, status, ReadReason.None, sw.ElapsedMilliseconds, candidates, pageCount, qrMs, ocrMs);

    private static ReceiptReadResult None(ReadReason reason, string? qrContent, Stopwatch sw,
        IReadOnlyList<string> candidates, int pageCount, long qrMs, long ocrMs, string? detail = null) =>
        new(qrContent, null, reason.ToStatus(), reason, sw.ElapsedMilliseconds, candidates, pageCount, qrMs, ocrMs, detail);
}
