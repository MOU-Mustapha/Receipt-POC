using SkiaSharp;

namespace ReceiptPoc.SampleGen;

/// <summary>
/// Draws receipt-like pages in PDF points (A4, 595 x 842). Callers scale the canvas for raster output.
/// The company is fictional and every page carries a "test sample" mark: these must never pass for real receipts.
/// </summary>
public sealed class Painter(TextKit t)
{
    public const float W = 595, H = 842;
    private const float R = W - 40, L = 40;

    private static readonly SKColor Ink = new(20, 20, 28);
    private static readonly SKColor Grey = new(105, 105, 115);
    private static readonly SKColor Rule = new(150, 150, 160);
    private static readonly SKColor Tint = new(236, 241, 248);

    public void Paint(SKCanvas c, PageSpec page, int damageSeed)
    {
        c.Clear(SKColors.White);
        switch (page)
        {
            case ReceiptPage rp: Receipt(c, rp.Spec, damageSeed); break;
            case NoticePage np: Notice(c, np); break;
        }
    }

    private Run Num(ReceiptSpec s, string latin) =>
        s.ArabicIndicDigits ? new Run(Digits.ToArabicIndic(latin), RunKind.ArabicDigits) : Run.Lat(latin);

    private void Header(SKCanvas c, string company)
    {
        t.DrawRight(c, Run.ArB(company), R, 58, 17, Ink);
        t.DrawLeft(c, Run.Lat("TEST SAMPLE - NOT A REAL RECEIPT"), L, 52, 7.5f, Grey);
        t.DrawRight(c, Run.Ar("عينة اختبار، ليست إيصالاً حقيقياً"), R, 78, 9, Grey);
        Line(c, 88, 1.2f);
    }

    private void Receipt(SKCanvas c, ReceiptSpec s, int damageSeed)
    {
        Header(c, s.Company);

        t.DrawCentered(c, Run.ArB("إيصال استهلاك الكهرباء"), W / 2, 118, 15, Ink);
        var monthRow = new[] { Run.Ar("عن شهر:"), Run.Ar(s.MonthName), Num(s, s.Year) };
        var mw = t.RowWidth(11, 5, monthRow);
        t.RowRtl(c, W / 2 + mw / 2, 138, 11, Ink, 5, monthRow);

        // subscriber block
        var y = 172f;
        const float step = 23f, size = 11f, gap = 8f;
        void Row(string label, params Run[] value)
        {
            t.RowRtl(c, R, y, size, Ink, gap, [Run.ArB(label + ":"), .. value]);
            y += step;
        }

        Row("اسم المشترك", Run.Ar(s.Subscriber));
        Row("العنوان", Num(s, s.HouseNo), Run.Ar(s.Street));
        Row("رقم الحساب", Num(s, s.Account));
        Row("رقم العداد", Num(s, s.Meter));
        Row("رقم الاشتراك", Num(s, s.SubscriberNo));
        Row("النشاط", Run.Ar("منزلي"));
        if (s.IdPlacement == IdPlacement.InfoBlock)
            foreach (var id in s.IdLines)
                Row(id.Label, IdRun(s, id));

        // readings table
        y += 8;
        var cols = new[] { "القراءة السابقة", "القراءة الحالية", "الاستهلاك ك.و.س", "قيمة الاستهلاك بالجنيه" };
        var vals = new[]
        {
            s.PrevReading.ToString(), s.CurrReading.ToString(),
            (s.CurrReading - s.PrevReading).ToString(), s.ConsumptionValue.ToString("0.00"),
        };
        var colW = (R - L) / cols.Length;
        using (var fill = new SKPaint { Color = Tint })
            c.DrawRect(L, y, R - L, 24, fill);
        using (var stroke = new SKPaint { Color = Rule, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f })
        {
            c.DrawRect(L, y, R - L, 50, stroke);
            c.DrawLine(L, y + 24, R, y + 24, stroke);
            for (var i = 1; i < cols.Length; i++)
                c.DrawLine(R - i * colW, y, R - i * colW, y + 50, stroke);
        }
        for (var i = 0; i < cols.Length; i++)
        {
            var cx = R - (i + 0.5f) * colW;
            t.DrawCentered(c, Run.ArB(cols[i]), cx, y + 17, 9.5f, Ink);
            t.DrawCentered(c, Num(s, vals[i]), cx, y + 42, 11, Ink);
        }
        y += 50 + 28;

        // charges
        Row("رسوم خدمة العملاء", Num(s, "5.00"), Run.Ar("جنيه"));
        Row("دمغة", Num(s, "1.50"), Run.Ar("جنيه"));
        Row("الإجمالي المستحق", Num(s, s.Total.ToString("0.00")), Run.Ar("جنيه"));
        Row("كود السداد", Num(s, s.PaymentCode));
        Row("تاريخ الإصدار", Num(s, s.IssueDate));

        // property box
        if (s.IdPlacement == IdPlacement.PropertyBox)
        {
            y += 6;
            var boxH = 34 + 23 * (s.IdLines.Count + 1);
            // right half only, so it never overlaps the QR codes on the left
            using (var stroke = new SKPaint { Color = Rule, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f })
                c.DrawRect(300, y, R - 300, boxH, stroke);
            t.DrawRight(c, Run.ArB("بيانات العقار"), R - 10, y + 20, 11, Ink);
            y += 44;
            t.RowRtl(c, R - 10, y, size, Ink, gap, Run.ArB("نوع العقار:"), Run.Ar("سكني"));
            y += step;
            foreach (var id in s.IdLines)
            {
                t.RowRtl(c, R - 10, y, size, Ink, gap, Run.ArB(id.Label + ":"), IdRun(s, id));
                y += step;
            }
        }

        // QR codes, bottom left
        var qy = 640f;
        for (var i = 0; i < s.Qrs.Count; i++)
            QrDraw.Draw(c, s.Qrs[i], L + i * 135, qy, 120, damageSeed + i);
        if (s.Qrs.Count > 0)
            t.DrawLeft(c, Run.Ar("امسح الكود للسداد الإلكتروني"), L + 4, qy + 136, 9, Grey);

        // footer
        t.DrawRight(c, Run.Ar("يرجى السداد خلال المدة المحددة تجنباً لرسوم التأخير."), R, 680, 9.5f, Grey);
        t.DrawRight(c, Run.Ar("خدمة العملاء متاحة على مدار الساعة."), R, 698, 9.5f, Grey);
        Line(c, 800, 0.8f);
        t.DrawCentered(c, Run.Ar("هذا المستند عينة اختبار مولدة آلياً"), W / 2, 818, 8.5f, Grey);
    }

    private Run IdRun(ReceiptSpec s, IdLine id) =>
        Digits.HasArabicIndic(id.Printed) ? new Run(id.Printed, RunKind.ArabicDigits) : Run.Lat(id.Printed);

    private void Notice(SKCanvas c, NoticePage n)
    {
        Header(c, "شركة الكهرباء النموذجية للتوزيع");
        t.DrawCentered(c, Run.ArB("إشعار هام للمشتركين"), W / 2, 130, 15, Ink);
        var lines = new[]
        {
            "نود إحاطة سيادتكم بأن مواعيد السداد قد تم تحديثها اعتباراً من الشهر الحالي.",
            "يمكن السداد من خلال المنافذ المعتمدة أو التطبيقات الإلكترونية.",
            "يرجى الاحتفاظ بهذا الإشعار مع الإيصال الشهري.",
            "الصفحة التالية تحتوي على تفاصيل الاستهلاك.",
        };
        var y = 180f;
        foreach (var l in lines)
        {
            t.DrawRight(c, Run.Ar(l), R, y, 11, Ink);
            y += 26;
        }
        y += 10;
        t.RowRtl(c, R, y, 11, Ink, 8, Run.ArB("رقم الحساب:"), Run.Lat(n.Account));
        t.DrawCentered(c, Run.Lat($"- {n.Index} -"), W / 2, 818, 9, Grey);
    }

    private static void Line(SKCanvas c, float y, float w)
    {
        using var p = new SKPaint { Color = Rule, StrokeWidth = w, IsAntialias = true };
        c.DrawLine(L, y, R, y, p);
    }
}

public static class Digits
{
    public static string ToArabicIndic(string s) =>
        string.Concat(s.Select(ch => ch is >= '0' and <= '9' ? (char)('٠' + (ch - '0')) : ch));

    public static bool HasArabicIndic(string s) => s.Any(ch => ch is >= '٠' and <= '٩');
}
