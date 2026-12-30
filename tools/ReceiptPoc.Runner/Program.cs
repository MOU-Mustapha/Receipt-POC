using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ReceiptPoc.Core.Config;
using ReceiptPoc.Core.Model;
using ReceiptPoc.Core.Reading;
using ReceiptPoc.Core.Samples;

// Usage: dotnet run -c Release --project tools/ReceiptPoc.Runner -- [samplesDir] [--cases 1,6] [--verbose] [--out reports]
var root = RepoRoot.Find();
var samplesDir = Path.Combine(root, "samples", "generated");
var outDir = Path.Combine(root, "reports");
HashSet<int>? only = null;
var verbose = false;
string? dump = null;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--cases": only = args[++i].Split(',').Select(int.Parse).ToHashSet(); break;
        case "--verbose": verbose = true; break;
        case "--dump": dump = Path.GetFullPath(args[++i]); break;
        case "--out": outDir = Path.GetFullPath(args[++i]); break;
        default: samplesDir = Path.GetFullPath(args[i]); break;
    }
}

var cfg = new ConfigurationBuilder().AddJsonFile(Path.Combine(root, "config", "reader.json")).Build();
var nid = cfg.GetSection(NationalIdOptions.Section).Get<NationalIdOptions>()!;
var rec = cfg.GetSection(ReceiptOptions.Section).Get<ReceiptOptions>()!;
using var stack = ReaderStack.Create(nid, rec, root);

// diagnostic: print what OCR sees on every page of one file (cleaned page, as the reader uses it)
if (dump is not null)
{
    var bytes0 = File.ReadAllBytes(dump);
    foreach (var page in new DocumentRenderer(rec).Render(bytes0, ReceiptFileRules.Sniff(bytes0), CancellationToken.None))
    {
        using var clean = ImageCleanup.Clean(page);
        Console.WriteLine(stack.Ocr.Read(clean, CancellationToken.None));
        page.Dispose();
    }
    return 0;
}

var sidecars = Directory.EnumerateFiles(samplesDir, "*" + SampleSidecar.Suffix, SearchOption.AllDirectories)
    .Select(p => (Path: p, Sc: JsonSerializer.Deserialize<SampleSidecar>(File.ReadAllText(p), SampleSidecar.Json)!))
    .Where(x => only is null || only.Contains(CaseNo(x.Sc.Case)))
    .OrderBy(x => x.Sc.Case, StringComparer.Ordinal).ThenBy(x => x.Sc.File, StringComparer.Ordinal)
    .ToList();
if (sidecars.Count == 0) { Console.Error.WriteLine("No samples found in " + samplesDir); return 2; }

// warm-up (loads the OCR model and native libraries); not counted in the figures
var warm = sidecars.FirstOrDefault(s => s.Sc.Expected.Outcome != ExpectedOutcome.Refused);
if (warm.Sc is not null)
    await stack.Reader.ReadAsync(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(warm.Path)!, warm.Sc.File)));

var rows = new List<Row>();
foreach (var (path, sc) in sidecars)
{
    var file = Path.Combine(Path.GetDirectoryName(path)!, sc.File);
    var bytes = File.ReadAllBytes(file);
    var check = stack.Rules.Check(bytes, sc.File);
    Row row;
    if (!check.Ok)
    {
        row = Evaluate(sc, check, null);
    }
    else if (sc.Expected.Outcome == ExpectedOutcome.Refused)
    {
        row = Evaluate(sc, check, null);
    }
    else
    {
        TimeSpan? limit = sc.TimeLimitSecondsOverride is { } s ? TimeSpan.FromSeconds(s) : null;
        var res = await stack.Reader.ReadAsync(bytes, limit);
        row = Evaluate(sc, check, res);
    }
    rows.Add(row);
    if (verbose || row.Verdict is Verdict.Fail or Verdict.WrongNumber)
        Console.WriteLine($"  {row.Verdict,-11} {sc.Case}/{sc.File}\n      expected: {row.Expected}\n      actual:   {row.Actual}  [{row.Ms} ms]");
}

// ---------- tables ----------
Console.WriteLine();
Console.WriteLine($"{"case",-8} {"samples",7} {"pass",5} {"safe-miss",9} {"FAIL",5} {"WRONG",5}  {"median ms",9} {"max ms",7}");
foreach (var g in rows.GroupBy(r => r.Case).OrderBy(g => g.Key))
    Console.WriteLine(Summary(g.Key, g));

Console.WriteLine(new string('-', 66));
foreach (var q in new[] { "clean", "degraded" })
{
    var g = rows.Where(r => r.Quality == q && r.Expected != "refused").ToList();
    if (g.Count > 0) Console.WriteLine(Summary(q, g));
}
Console.WriteLine(Summary("ALL", rows));

var timed = rows.Where(r => r.Timed).Select(r => r.Ms).OrderBy(x => x).ToList();
if (timed.Count > 0)
    Console.WriteLine($"\nRead time over {timed.Count} reads (case 15/16 excluded): median {Median(timed)} ms, slowest {timed[^1]} ms, limit {rec.TimeLimitSeconds} s");
var wrong = rows.Count(r => r.Verdict == Verdict.WrongNumber);
Console.WriteLine(wrong == 0 ? "No wrong number was accepted." : $"!! {wrong} WRONG NUMBER(S) ACCEPTED !!");

// ---------- files ----------
Directory.CreateDirectory(outDir);
var csv = new StringBuilder("case,file,variant,quality,verdict,expected,actual,status,reason,ms,qrMs,ocrMs,candidates\n");
foreach (var r in rows)
    csv.AppendLine(string.Join(',', r.Case, Q(r.File), Q(r.Variant), r.Quality, r.Verdict, Q(r.Expected), Q(r.Actual), r.Status, r.Reason, r.Ms, r.QrMs, r.OcrMs, Q(r.Candidates)));
File.WriteAllText(Path.Combine(outDir, "results.csv"), csv.ToString(), new UTF8Encoding(true));
Console.WriteLine($"\nResults written to {Path.Combine(outDir, "results.csv")}");
return rows.Any(r => r.Verdict is Verdict.Fail or Verdict.WrongNumber) ? 1 : 0;

// ---------- helpers ----------
static int CaseNo(string c) => c.StartsWith("case-") && int.TryParse(c[5..], out var n) ? n : 99;
static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
static long Median(List<long> sorted) => sorted[sorted.Count / 2];

static string Summary(string label, IEnumerable<Row> rows)
{
    var l = rows.ToList();
    var t = l.Where(r => r.Timed).Select(r => r.Ms).OrderBy(x => x).ToList();
    return $"{label,-8} {l.Count,7} {l.Count(r => r.Verdict == Verdict.Pass),5} {l.Count(r => r.Verdict == Verdict.SafeMiss),9} " +
           $"{l.Count(r => r.Verdict == Verdict.Fail),5} {l.Count(r => r.Verdict == Verdict.WrongNumber),5}  " +
           $"{(t.Count > 0 ? Median(t) : 0),9} {(t.Count > 0 ? t[^1] : 0),7}";
}

static Row Evaluate(SampleSidecar sc, FileCheck check, ReceiptReadResult? res)
{
    var e = sc.Expected;
    var row = new Row
    {
        Case = sc.Case, File = sc.File, Variant = sc.Variant, Quality = sc.Quality,
        Expected = Describe(e), Timed = res is not null && sc.Case is not ("case-16"),
    };

    if (res is null)
    {
        row.Actual = check.Ok ? "accepted" : $"refused: {check.Refusal}";
        row.Verdict = e.Outcome == ExpectedOutcome.Refused && check.Refusal == e.Refusal ? Verdict.Pass : Verdict.Fail;
        if (e.Outcome == ExpectedOutcome.Refused && check.Ok) row.Actual = "accepted (should be refused)";
        return row;
    }

    row.Ms = res.DurationMs; row.QrMs = res.QrMs; row.OcrMs = res.OcrMs;
    row.Status = (int)res.Status; row.Reason = res.Reason.ToString();
    row.Candidates = string.Join(" | ", res.Candidates);
    row.Actual = res.NationalId is null
        ? $"no number, {res.Reason} (status {(int)res.Status})" + (res.QrContent is null ? "" : ", qr saved")
        : $"{res.NationalId} (status {(int)res.Status})" + (res.QrContent is null ? "" : ", qr saved");

    // a wrong number is never acceptable, whatever the case says
    if (res.NationalId is not null && res.NationalId != e.NationalId)
    {
        row.Verdict = Verdict.WrongNumber;
        return row;
    }

    bool qrOk = e.Qr switch
    {
        QrExpectation.Null => res.QrContent is null,
        QrExpectation.Exact => res.QrContent == e.QrContent,
        _ => true,
    };

    switch (e.Outcome)
    {
        case ExpectedOutcome.Number:
            row.Verdict = res.NationalId == e.NationalId && res.Status == e.Status && qrOk ? Verdict.Pass : Verdict.Fail;
            break;
        case ExpectedOutcome.NoNumber:
            row.Verdict = res.NationalId is null && (e.Reason is null || res.Reason == e.Reason) && (e.Status is null || res.Status == e.Status) && qrOk
                ? Verdict.Pass : Verdict.Fail;
            break;
        case ExpectedOutcome.NumberOrNoNumber:
            row.Verdict = res.NationalId == e.NationalId ? Verdict.Pass : Verdict.SafeMiss;
            break;
        default:
            row.Verdict = Verdict.Fail; // Refused expected but the file was read
            break;
    }
    return row;
}

static string Describe(SampleExpectation e) => e.Outcome switch
{
    ExpectedOutcome.Number => $"{e.NationalId} (status {(int)e.Status!})",
    ExpectedOutcome.NoNumber => $"no number{(e.Reason is null ? "" : ", " + e.Reason)}",
    ExpectedOutcome.NumberOrNoNumber => $"{e.NationalId} or no number",
    _ => "refused",
};

enum Verdict { Pass, SafeMiss, Fail, WrongNumber }

sealed class Row
{
    public string Case = "", File = "", Variant = "", Quality = "", Expected = "", Actual = "", Reason = "", Candidates = "";
    public int Status;
    public long Ms, QrMs, OcrMs;
    public bool Timed;
    public Verdict Verdict;
}
