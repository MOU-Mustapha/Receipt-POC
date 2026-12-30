using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ReceiptPoc.Core.Samples;
using ReceiptPoc.SampleGen;
using SkiaSharp;

// Usage: dotnet run --project tools/ReceiptPoc.SampleGen -- [--out <dir>] [--no-degraded] [--cases 1,6,15]
var root = Repo.Root();
var outDir = Path.Combine(root, "samples", "generated");
var degraded = true;
HashSet<int>? only = null;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--out": outDir = Path.GetFullPath(args[++i]); break;
        case "--no-degraded": degraded = false; break;
        case "--cases": only = args[++i].Split(',').Select(int.Parse).ToHashSet(); break;
        default: Console.Error.WriteLine($"Unknown argument {args[i]}"); return 2;
    }
}

if (Directory.Exists(outDir))
    foreach (var d in Directory.GetDirectories(outDir, "case-*"))
        if (only is null || only.Contains(int.Parse(Path.GetFileName(d)[5..])))
            Directory.Delete(d, recursive: true);
Directory.CreateDirectory(outDir);

var sw = Stopwatch.StartNew();
using var text = new TextKit(Path.Combine(root, "assets", "fonts"));
var painter = new Painter(text);
var render = new Render(painter);
var manifest = new List<SampleSidecar>();

void Write(string dir, string file, string variant, SampleExpectation exp, string notes, string quality = "clean", double? limit = null)
{
    var caseName = Path.GetFileName(dir);
    var sc = new SampleSidecar
    {
        Case = caseName, Variant = variant, File = file, Quality = quality,
        Expected = exp, Notes = notes, TimeLimitSecondsOverride = limit,
    };
    File.WriteAllText(Path.Combine(dir, file + SampleSidecar.Suffix), JsonSerializer.Serialize(sc, SampleSidecar.Json), Encoding.UTF8);
    manifest.Add(sc);
}

foreach (var (caseNo, title, bases) in Cases.All())
{
    if (only is not null && !only.Contains(caseNo)) continue;
    var dir = Path.Combine(outDir, $"case-{caseNo:00}");
    Directory.CreateDirectory(dir);
    Console.WriteLine($"case {caseNo,2}  {title}");

    for (var b = 0; b < bases.Count; b++)
    {
        var cb = bases[b];
        var seed = caseNo * 1000 + b;
        var rnd = new Random(seed);
        var single = cb.Pages.Count == 1;
        double? limit = caseNo == 16 ? 0.05 : null;

        // Degraded copies: the right number, or no number. Negative cases must stay "no number".
        var degradedExp = cb.Negative
            ? new SampleExpectation { Outcome = ExpectedOutcome.NoNumber, Qr = QrExpectation.Any }
            : new SampleExpectation { Outcome = ExpectedOutcome.NumberOrNoNumber, NationalId = cb.Clean.NationalId, Qr = QrExpectation.Any };

        if (caseNo == 14)
        {
            // phone photos only
            using var src = render.Raster(cb.Pages[0], 200, seed);
            var shots = new (string Name, Func<SKBitmap> Make)[]
            {
                ("phone-far", () => Degrade.Photo(src, rnd, 0.9f, 1000)),
                ("phone-dark", () => { using var p = Degrade.Photo(src, rnd, 1.0f, 1300); return Degrade.Jpeg(p, 45); }),
                ("phone-blurry", () => { using var p = Degrade.Photo(src, rnd, 0.7f, 1400); return Degrade.Blur(p, 2.2f); }),
            };
            foreach (var (name, make) in shots)
            {
                using var bmp = make();
                var file = $"{cb.Id}-{name}.jpg";
                Render.Save(bmp, Path.Combine(dir, file), 70);
                Write(dir, file, $"{cb.Id}/{name}", cb.Clean, cb.Notes, "degraded");
            }
            continue;
        }

        // clean raster
        if (single)
        {
            using var bmp = render.Raster(cb.Pages[0], 200, seed);
            var file = $"{cb.Id}-clean.png";
            Render.Save(bmp, Path.Combine(dir, file));
            Write(dir, file, $"{cb.Id}/clean-png", cb.Clean, cb.Notes, limit: limit);
        }

        // clean vector PDF
        {
            var file = $"{cb.Id}-clean.pdf";
            render.VectorPdf(Path.Combine(dir, file), cb.Pages, seed);
            Write(dir, file, $"{cb.Id}/clean-pdf", cb.Clean, cb.Notes, limit: limit);
        }

        // case 13: a scanned (image) PDF too, still clean
        if (caseNo == 13)
        {
            var pages = cb.Pages.Select(p => render.Raster(p, 200, seed)).ToList();
            var file = $"{cb.Id}-scan.pdf";
            Render.ImagePdf(Path.Combine(dir, file), pages);
            pages.ForEach(p => p.Dispose());
            Write(dir, file, $"{cb.Id}/scan-pdf", cb.Clean, cb.Notes);
        }

        if (!degraded || !single || caseNo == 16) continue;

        using var hi = render.Raster(cb.Pages[0], 200, seed);
        var angle = (5 + (float)rnd.NextDouble() * 5) * (rnd.Next(2) == 0 ? -1 : 1);
        var variants = new (string Name, string Ext, Func<SKBitmap> Make, int Quality)[]
        {
            ("blur", ".png", () => Degrade.Blur(hi, 2.0f), 0),
            ("tilt", ".png", () => Degrade.Tilt(hi, angle), 0),
            ("lowres", ".png", () => render.Raster(cb.Pages[0], 96, seed), 0),
            ("jpeg", ".jpg", () => Degrade.Jpeg(hi, 15), 15),
            ("photo", ".jpg", () => Degrade.Photo(hi, rnd, 0.6f, 1500), 75),
        };
        foreach (var (name, ext, make, q) in variants)
        {
            using var bmp = make();
            var file = $"{cb.Id}-{name}{ext}";
            Render.Save(bmp, Path.Combine(dir, file), q == 0 ? 92 : q);
            Write(dir, file, $"{cb.Id}/{name}", degradedExp, $"{cb.Notes} [{name}]", "degraded");
        }

        // scanned PDF: slightly tilted, soft, compressed
        {
            using var lo = render.Raster(cb.Pages[0], 150, seed);
            using var t1 = Degrade.Tilt(lo, angle / 3);
            using var t2 = Degrade.Blur(t1, 0.8f);
            using var t3 = Degrade.Jpeg(t2, 55);
            var file = $"{cb.Id}-scan.pdf";
            Render.ImagePdf(Path.Combine(dir, file), [t3]);
            Write(dir, file, $"{cb.Id}/scan-pdf", degradedExp, $"{cb.Notes} [scan-pdf]", "degraded");
        }
    }
}

if (only is null || only.Contains(15))
{
    var dir = Path.Combine(outDir, "case-15");
    Directory.CreateDirectory(dir);
    Console.WriteLine("case 15  Files refused before reading");
    new BadFiles(render, (d, f, v, e, n) => Write(d, f, v, e, n)).Generate(dir);
}

// manifest of everything generated in this run (other cases' files keep their own sidecars)
var csv = new StringBuilder("case,file,variant,quality,outcome,nationalId,status,reason,refusal\n");
foreach (var m in manifest)
    csv.AppendLine(string.Join(',', m.Case, m.File, m.Variant, m.Quality, m.Expected.Outcome,
        m.Expected.NationalId, m.Expected.Status, m.Expected.Reason, m.Expected.Refusal));
File.WriteAllText(Path.Combine(outDir, "manifest.csv"), csv.ToString(), new UTF8Encoding(true));

Console.WriteLine($"\n{manifest.Count} samples in {outDir} ({sw.Elapsed.TotalSeconds:0.0} s)");
foreach (var g in manifest.GroupBy(m => m.Quality))
    Console.WriteLine($"  {g.Key,-9} {g.Count()}");
return 0;

static class Repo
{
    public static string Root()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ReceiptPoc.slnx"))) return d.FullName;
        throw new InvalidOperationException("Run from inside the ReceiptPoc repository (ReceiptPoc.slnx not found).");
    }
}
