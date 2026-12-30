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
    string? Detail = null);

/// <summary>
/// Runs the pipeline: render → straighten → clean up → QR → extract the number from the QR text.
/// An empty number is always better than a wrong one: any doubt ends as "no number" with a reason.
/// </summary>
public sealed class ReceiptReader(
    ReceiptOptions options,
    DocumentRenderer renderer,
    QrReader qr,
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
            return None(ReadReason.TimedOut, null, sw, [], 0, 0, $"Over the {limit.TotalSeconds:0.##} s limit.");
        }
    }

    private ReceiptReadResult ReadCore(byte[] bytes, Stopwatch sw, CancellationToken ct)
    {
        var pages = new List<SKBitmap>();
        var cleaned = new List<SKBitmap>();
        var candidates = new List<string>();
        long qrMs = 0;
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
                return None(ReadReason.SeveralCandidates, qrTexts.FirstOrDefault(), sw, candidates, pages.Count, qrMs);
            if (qrValid.Count == 1)
                return Found(qrValid[0].Number, qrValid[0].Text, NationalIdStatus.ReadFromQr, sw, candidates, pages.Count, qrMs);

            // The number comes only from the QR code. No QR number: say why.
            var reason = qrTexts.Count > 0 ? ReadReason.QrWithoutNumber
                : unreadable ? ReadReason.QrUnreadable
                : ReadReason.NoQrAndNoTextMatch;
            return None(reason, qrTexts.FirstOrDefault(), sw, candidates, pages.Count, qrMs);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            return None(ReadReason.ReadError, null, sw, candidates, pages.Count, qrMs, e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            pages.ForEach(p => p.Dispose());
            cleaned.ForEach(p => p.Dispose());
        }
    }

    private static ReceiptReadResult Found(string number, string? qrContent, NationalIdStatus status, Stopwatch sw,
        List<string> candidates, int pageCount, long qrMs) =>
        new(qrContent, number, status, ReadReason.None, sw.ElapsedMilliseconds, candidates, pageCount, qrMs);

    private static ReceiptReadResult None(ReadReason reason, string? qrContent, Stopwatch sw,
        IReadOnlyList<string> candidates, int pageCount, long qrMs, string? detail = null) =>
        new(qrContent, null, reason.ToStatus(), reason, sw.ElapsedMilliseconds, candidates, pageCount, qrMs, detail);
}
