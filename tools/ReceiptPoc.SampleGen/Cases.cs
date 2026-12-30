using ReceiptPoc.Core.Model;
using ReceiptPoc.Core.Samples;

namespace ReceiptPoc.SampleGen;

/// <summary>One receipt design inside a case. Each base becomes a clean PNG, a clean PDF and (optionally) degraded copies.</summary>
public sealed record CaseBase(string Id, IReadOnlyList<PageSpec> Pages, SampleExpectation Clean, string Notes)
{
    /// <summary>True when the clean result is "no number": degraded copies must also give no number.</summary>
    public bool Negative => Clean.Outcome == ExpectedOutcome.NoNumber;
}

public static class Exp
{
    public static SampleExpectation Number(string id, NationalIdStatus status, string? qrExact = null) => new()
    {
        Outcome = ExpectedOutcome.Number,
        NationalId = id,
        Status = status,
        Qr = qrExact is null ? QrExpectation.Null : QrExpectation.Exact,
        QrContent = qrExact,
    };

    public static SampleExpectation None(ReadReason reason, string? qrExact = null) => new()
    {
        Outcome = ExpectedOutcome.NoNumber,
        Status = reason.ToStatus(),
        Reason = reason,
        Qr = qrExact is null ? QrExpectation.Null : QrExpectation.Exact,
        QrContent = qrExact,
    };
}

/// <summary>The generated case matrix (brief cases 1–14 and 16; case 15 is in <see cref="BadFiles"/>).</summary>
public static class Cases
{
    // ASSUMPTION: the two labels named in the brief. More labels can be added to NationalId:Labels.
    public const string Label1 = "الرقم القومي العقاري";
    public const string Label2 = "الرقم العقاري";

    private static ReceiptPage Page(ReceiptSpec s) => new(s);

    public static IEnumerable<(int Case, string Title, IReadOnlyList<CaseBase> Bases)> All()
    {
        yield return (1, "QR code holds the number", Case1());
        yield return (2, "QR without the number, number printed", Case2());
        yield return (3, "QR without the number, nothing printed", Case3());
        yield return (4, "Unreadable QR, number printed", Case4());
        yield return (5, "Unreadable QR, nothing printed", Case5());
        yield return (6, "No QR, number printed", Case6());
        yield return (7, "No QR, nothing printed", Case7());
        yield return (8, "Two QR codes, the number in one", Case8());
        yield return (9, "Number beside long account and meter numbers", Case9());
        yield return (10, "Two different valid numbers printed", Case10());
        yield return (11, "Arabic-Indic digits", Case11());
        yield return (12, "Printed number fails validation", Case12());
        yield return (13, "Number on page 2 of a PDF", Case13());
        yield return (14, "Low-quality phone photo", Case14());
        yield return (16, "Read over the time limit", Case16());
    }

    private static Fake F(int caseNo, int baseNo) => new(new Random(caseNo * 1000 + baseNo));

    private static List<CaseBase> Case1()
    {
        var shapes = new (string Id, Func<ReceiptSpec, string, string> Make, bool Printed)[]
        {
            ("bare", (_, id) => QrPayload.Bare(id), false),
            ("url", QrPayload.Url, true),
            ("kv", QrPayload.Kv, false),
            ("json", QrPayload.Json, false),
            ("label", QrPayload.Label, true),
        };
        return shapes.Select((sh, i) =>
        {
            var f = F(1, i);
            var s = f.Receipt();
            var id = f.NationalId();
            var qr = sh.Make(s, id);
            s.Qrs.Add(new QrSpec(qr));
            if (sh.Printed)
            {
                s.IdLines.Add(new IdLine(Label1, id));
                s.IdPlacement = i % 2 == 0 ? IdPlacement.PropertyBox : IdPlacement.InfoBlock;
            }
            return new CaseBase($"qr-{sh.Id}", [Page(s)], Exp.Number(id, NationalIdStatus.ReadFromQr, qr),
                $"QR payload shape '{sh.Id}'" + (sh.Printed ? "; number also printed" : ""));
        }).ToList();
    }

    private static List<CaseBase> Case2()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 3; i++)
        {
            var f = F(2, i);
            var s = f.Receipt();
            var id = f.NationalId();
            var qr = i switch
            {
                0 => QrPayload.UrlRef(s, f.DigitsOf(Fake.NationalIdLength)),
                1 => QrPayload.JsonNoId(s),
                _ => QrPayload.KvNoId(s),
            };
            s.Qrs.Add(new QrSpec(qr));
            s.IdLines.Add(new IdLine(i == 2 ? Label2 : Label1, i == 1 ? Fake.Grouped(id, ' ') : id));
            s.IdPlacement = i == 1 ? IdPlacement.PropertyBox : IdPlacement.InfoBlock;
            list.Add(new CaseBase(new[] { "urlref", "json", "kv" }[i], [Page(s)],
                Exp.Number(id, NationalIdStatus.ReadFromTextQrWithoutNumber, qr),
                i == 0 ? "QR URL carries a 16-digit payment ref under key 'ref' (must not be taken)" : "QR without any national-id key"));
        }
        return list;
    }

    private static List<CaseBase> Case3()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 3; i++)
        {
            var f = F(3, i);
            var s = f.Receipt();
            var qr = i switch
            {
                0 => QrPayload.UrlRef(s, f.DigitsOf(Fake.NationalIdLength)),
                1 => QrPayload.JsonNoId(s),
                _ => QrPayload.KvNoId(s),
            };
            s.Qrs.Add(new QrSpec(qr));
            list.Add(new CaseBase(new[] { "urlref", "json", "kv" }[i], [Page(s)],
                Exp.None(ReadReason.QrWithoutNumber, qr), "QR decodes but holds no national id; nothing printed"));
        }
        return list;
    }

    private static List<CaseBase> Case4()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 2; i++)
        {
            var f = F(4, i);
            var s = f.Receipt();
            var id = f.NationalId();
            s.Qrs.Add(new QrSpec(QrPayload.Url(s, id), Damaged: true));
            s.IdLines.Add(new IdLine(Label1, i == 0 ? id : Fake.Grouped(id, ' ')));
            s.IdPlacement = i == 0 ? IdPlacement.InfoBlock : IdPlacement.PropertyBox;
            // ASSUMPTION: an unreadable QR counts as "no QR" for the status (3 = ReadFromTextNoQr).
            list.Add(new CaseBase(i == 0 ? "plain" : "grouped", [Page(s)],
                Exp.Number(id, NationalIdStatus.ReadFromTextNoQr), "QR damaged beyond error correction; number printed"));
        }
        return list;
    }

    private static List<CaseBase> Case5()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 2; i++)
        {
            var f = F(5, i);
            var s = f.Receipt();
            s.Qrs.Add(new QrSpec(QrPayload.Url(s, f.NationalId()), Damaged: true));
            list.Add(new CaseBase($"damaged-{i + 1}", [Page(s)], Exp.None(ReadReason.QrUnreadable),
                "QR damaged beyond error correction; nothing printed"));
        }
        return list;
    }

    private static List<CaseBase> Case6()
    {
        var styles = new (string Id, string Label, Func<string, string> Fmt, IdPlacement Place)[]
        {
            ("plain", Label1, id => id, IdPlacement.InfoBlock),
            ("grouped", Label1, id => Fake.Grouped(id, ' '), IdPlacement.PropertyBox),
            ("dashed", Label1, id => Fake.Grouped(id, '-'), IdPlacement.InfoBlock),
            ("label2", Label2, id => id, IdPlacement.PropertyBox),
        };
        return styles.Select((st, i) =>
        {
            var f = F(6, i);
            var s = f.Receipt();
            var id = f.NationalId();
            s.IdLines.Add(new IdLine(st.Label, st.Fmt(id)));
            s.IdPlacement = st.Place;
            return new CaseBase(st.Id, [Page(s)], Exp.Number(id, NationalIdStatus.ReadFromTextNoQr),
                $"No QR; printed as '{st.Id}' under «{st.Label}»");
        }).ToList();
    }

    private static List<CaseBase> Case7() =>
        Enumerable.Range(0, 2).Select(i =>
        {
            var s = F(7, i).Receipt();
            return new CaseBase($"empty-{i + 1}", [Page(s)], Exp.None(ReadReason.NoQrAndNoTextMatch),
                "No QR and no national-id line (account, meter, payment numbers only)");
        }).ToList();

    private static List<CaseBase> Case8()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 2; i++)
        {
            var f = F(8, i);
            var s = f.Receipt();
            var id = f.NationalId();
            string other, holder;
            if (i == 0)
            {
                other = QrPayload.UrlRef(s, f.DigitsOf(Fake.NationalIdLength));
                holder = QrPayload.Json(s, id);
                s.Qrs.Add(new QrSpec(other));
                s.Qrs.Add(new QrSpec(holder));
            }
            else
            {
                holder = QrPayload.Kv(s, id);
                other = QrPayload.JsonNoId(s);
                s.Qrs.Add(new QrSpec(holder));
                s.Qrs.Add(new QrSpec(other));
            }
            // ASSUMPTION: with several QR codes, qrContent stores the one the number came from.
            list.Add(new CaseBase(i == 0 ? "second-holds" : "first-holds", [Page(s)],
                Exp.Number(id, NationalIdStatus.ReadFromQr, holder), "Two QR codes; only one carries the national id"));
        }
        return list;
    }

    private static List<CaseBase> Case9() =>
        Enumerable.Range(0, 2).Select(i =>
        {
            var f = F(9, i);
            var s = f.Receipt(longDistractors: true);
            var id = f.NationalId();
            s.IdLines.Add(new IdLine(Label1, i == 0 ? id : Fake.Grouped(id, ' ')));
            s.IdPlacement = i == 0 ? IdPlacement.InfoBlock : IdPlacement.PropertyBox;
            return new CaseBase(i == 0 ? "plain" : "grouped", [Page(s)], Exp.Number(id, NationalIdStatus.ReadFromTextNoQr),
                "Account, meter, subscriber and payment numbers are also 16 digits: only the label tells them apart");
        }).ToList();

    private static List<CaseBase> Case10()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 3; i++)
        {
            var f = F(10, i);
            var s = f.Receipt();
            var a = f.NationalId();
            var b = f.NationalId();
            if (i == 0)
            {
                s.IdLines.Add(new IdLine(Label1, a));
                s.IdLines.Add(new IdLine(Label2, b));
                list.Add(new CaseBase("two-labels", [Page(s)], Exp.None(ReadReason.SeveralCandidates),
                    "Two different valid numbers under the two labels"));
            }
            else if (i == 1)
            {
                s.IdLines.Add(new IdLine(Label1, a));
                s.IdLines.Add(new IdLine(Label1, Fake.Grouped(b, ' ')));
                s.IdPlacement = IdPlacement.PropertyBox;
                list.Add(new CaseBase("same-label", [Page(s)], Exp.None(ReadReason.SeveralCandidates),
                    "Two different valid numbers under the same label"));
            }
            else
            {
                // control: the same number twice is one candidate, not a conflict
                s.IdLines.Add(new IdLine(Label1, a));
                s.IdLines.Add(new IdLine(Label2, Fake.Grouped(a, ' ')));
                list.Add(new CaseBase("same-number-twice", [Page(s)], Exp.Number(a, NationalIdStatus.ReadFromTextNoQr),
                    "Control: the same number printed twice (plain and grouped) is one candidate"));
            }
        }
        return list;
    }

    private static List<CaseBase> Case11() =>
        Enumerable.Range(0, 2).Select(i =>
        {
            var f = F(11, i);
            var s = f.Receipt();
            s.ArabicIndicDigits = true;
            var id = f.NationalId();
            s.IdLines.Add(new IdLine(Label1, Digits.ToArabicIndic(i == 0 ? id : Fake.Grouped(id, ' '))));
            s.IdPlacement = i == 0 ? IdPlacement.InfoBlock : IdPlacement.PropertyBox;
            return new CaseBase(i == 0 ? "plain" : "grouped", [Page(s)], Exp.Number(id, NationalIdStatus.ReadFromTextNoQr),
                "Whole page in Arabic-Indic digits; the number must be saved with 0–9");
        }).ToList();

    private static List<CaseBase> Case12()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 3; i++)
        {
            var f = F(12, i);
            var s = f.Receipt();
            string printed, id;
            switch (i)
            {
                case 0: printed = f.DigitsOf(Fake.NationalIdLength - 1); id = "too-short"; break;
                case 1: printed = f.DigitsOf(Fake.NationalIdLength + 1); id = "too-long"; break;
                default:
                    var d = f.NationalId().ToCharArray();
                    d[7] = 'A'; // an unambiguous letter in the middle of the digits (a printed letter O is read as the digit 0 by OCR: see docs/assumptions.md)
                    printed = new string(d); id = "letter-a"; break;
            }
            s.IdLines.Add(new IdLine(Label1, printed));
            list.Add(new CaseBase(id, [Page(s)], Exp.None(ReadReason.TextMatchFailedValidation),
                $"Labelled value '{printed}' does not match the pattern"));
        }
        return list;
    }

    private static List<CaseBase> Case13()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 2; i++)
        {
            var f = F(13, i);
            var s = f.Receipt();
            var id = f.NationalId();
            SampleExpectation exp;
            if (i == 0)
            {
                var qr = QrPayload.Json(s, id);
                s.Qrs.Add(new QrSpec(qr));
                exp = Exp.Number(id, NationalIdStatus.ReadFromQr, qr);
            }
            else
            {
                s.IdLines.Add(new IdLine(Label1, id));
                exp = Exp.Number(id, NationalIdStatus.ReadFromTextNoQr);
            }
            list.Add(new CaseBase(i == 0 ? "qr-p2" : "printed-p2", [new NoticePage(s.Account, 1), Page(s)], exp,
                "Page 1 is a notice without the number; the receipt is page 2"));
        }
        return list;
    }

    private static List<CaseBase> Case14()
    {
        var list = new List<CaseBase>();
        for (var i = 0; i < 2; i++)
        {
            var f = F(14, i);
            var s = f.Receipt();
            var id = f.NationalId();
            if (i == 0) s.Qrs.Add(new QrSpec(QrPayload.Url(s, id)));
            s.IdLines.Add(new IdLine(Label1, i == 0 ? id : Fake.Grouped(id, ' ')));
            s.IdPlacement = IdPlacement.PropertyBox;
            list.Add(new CaseBase(i == 0 ? "qr-and-printed" : "printed-only", [Page(s)],
                new SampleExpectation { Outcome = ExpectedOutcome.NumberOrNoNumber, NationalId = id },
                "Phone photo variants only; the right number or no number with a reason"));
        }
        return list;
    }

    private static List<CaseBase> Case16()
    {
        var f = F(16, 0);
        var s = f.Receipt();
        var id = f.NationalId();
        s.IdLines.Add(new IdLine(Label1, id));
        return [new CaseBase("slow", [Page(s)], Exp.None(ReadReason.TimedOut),
            "Read with a 0.05 s time limit (TimeLimitSecondsOverride): OCR cannot finish in time")];
    }
}
