using System.Collections.Concurrent;
using ReceiptPoc.Core.Config;
using SkiaSharp;
using Tesseract;

namespace ReceiptPoc.Core.Reading;

/// <summary>Extracts printed text (Arabic + English, Tesseract "best" models). Engines are pooled: one engine is not thread safe.</summary>
public sealed class OcrReader : IDisposable
{
    private readonly string _dataPath;
    private readonly string _languages;
    private readonly ConcurrentBag<TesseractEngine> _pool = new();

    public OcrReader(ReceiptOptions o, string repoRoot)
    {
        _dataPath = Path.IsPathRooted(o.TessdataPath) ? o.TessdataPath : Path.Combine(repoRoot, o.TessdataPath);
        _languages = o.OcrLanguages;
        if (!File.Exists(Path.Combine(_dataPath, "ara.traineddata")))
            throw new FileNotFoundException($"Tesseract data not found in '{_dataPath}'. Run scripts/get-tessdata.ps1.");
    }

    public string Read(SKBitmap page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!_pool.TryTake(out var engine))
            engine = new TesseractEngine(_dataPath, _languages, EngineMode.LstmOnly);
        try
        {
            using var data = SKImage.FromBitmap(page).Encode(SKEncodedImageFormat.Png, 100);
            using var pix = Pix.LoadFromMemory(data.ToArray());
            using var result = engine.Process(pix, PageSegMode.Auto);
            return LinesWithVisualDigitOrder(result);
        }
        finally
        {
            _pool.Add(engine);
        }
    }

    /// <summary>
    /// In a right-to-left line Tesseract's text order puts the groups of "4807 6495 3479 3520" in reverse
    /// (3520 3479 6495 4807), which still looks like a valid number. So each line is rebuilt from word boxes:
    /// a run of adjacent digit words is put in left-to-right pixel order, the way digits are printed.
    /// </summary>
    private static string LinesWithVisualDigitOrder(Page page)
    {
        var sb = new System.Text.StringBuilder();
        var line = new List<(string Text, int X)>();

        void Flush()
        {
            var i = 0;
            while (i < line.Count)
            {
                if (!IsDigitWord(line[i].Text)) { sb.Append(line[i].Text).Append(' '); i++; continue; }
                var j = i;
                while (j < line.Count && IsDigitWord(line[j].Text)) j++;
                foreach (var w in line.Skip(i).Take(j - i).OrderBy(w => w.X)) sb.Append(w.Text).Append(' ');
                i = j;
            }
            sb.AppendLine();
            line.Clear();
        }

        using var it = page.GetIterator();
        it.Begin();
        do
        {
            var text = it.GetText(PageIteratorLevel.Word)?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                it.TryGetBoundingBox(PageIteratorLevel.Word, out var r);
                line.Add((text, r.X1));
            }
            if (it.IsAtFinalOf(PageIteratorLevel.TextLine, PageIteratorLevel.Word)) Flush();
        } while (it.Next(PageIteratorLevel.Word));
        if (line.Count > 0) Flush();
        return sb.ToString();
    }

    private static bool IsDigitWord(string w) => TextNormalizer.Digits(w).All(c => char.IsAsciiDigit(c) || c is '-' or '–');

    public void Dispose()
    {
        while (_pool.TryTake(out var e)) e.Dispose();
    }
}
