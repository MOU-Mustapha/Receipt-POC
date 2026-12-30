namespace ReceiptPoc.SampleGen;

/// <summary>Fictional receipt data. Nothing here belongs to a real person, account or company.</summary>
public sealed class Fake(Random r)
{
    /// <summary>
    /// ASSUMPTION: the national id is a 16-digit placeholder (matches NationalId:Pattern in the reader's config).
    /// Not the official format, which is not published.
    /// </summary>
    public const int NationalIdLength = 16;

    private static readonly string[] Names =
        ["أحمد محمد علي", "منى حسن إبراهيم", "محمود سعيد عبد الله", "سارة خالد يوسف", "عمر طارق مصطفى", "هدى سامي فؤاد"];
    private static readonly string[] Streets =
        ["شارع النصر، الحي الأول، مدينة نموذجية", "شارع الجمهورية، المنطقة الثالثة", "شارع الحرية، الحي الخامس", "شارع السلام، المجاورة الثانية"];
    private static readonly string[] Months = ["سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"];

    public Random Rnd => r;

    public string DigitsOf(int n)
    {
        var chars = new char[n];
        chars[0] = (char)('1' + r.Next(9));
        for (var i = 1; i < n; i++) chars[i] = (char)('0' + r.Next(10));
        return new string(chars);
    }

    public string NationalId() => DigitsOf(NationalIdLength);

    /// <summary>A normal receipt. <paramref name="longDistractors"/>: account, meter, subscriber and payment numbers
    /// also get the national id's length, so only the labels can tell them apart (case 9).</summary>
    public ReceiptSpec Receipt(bool longDistractors = false)
    {
        var prev = 10000 + r.Next(40000);
        var used = 120 + r.Next(600);
        var value = Math.Round(used * 1.35m, 2);
        int L(int normal) => longDistractors ? NationalIdLength : normal;
        return new ReceiptSpec
        {
            Subscriber = Names[r.Next(Names.Length)],
            Street = Streets[r.Next(Streets.Length)],
            HouseNo = (1 + r.Next(120)).ToString(),
            MonthName = Months[r.Next(Months.Length)],
            Account = DigitsOf(L(12)),
            Meter = DigitsOf(L(9)),
            SubscriberNo = DigitsOf(L(10)),
            PaymentCode = DigitsOf(L(14)),
            PrevReading = prev,
            CurrReading = prev + used,
            ConsumptionValue = value,
            Total = value + 6.50m,
        };
    }

    public static string Grouped(string id, char sep) =>
        string.Join(sep, Enumerable.Range(0, (id.Length + 3) / 4).Select(i => id.Substring(i * 4, Math.Min(4, id.Length - i * 4))));
}

/// <summary>QR payload shapes. ASSUMPTION: the real receipts' QR format is unknown; these cover the common shapes.</summary>
public static class QrPayload
{
    private const string Host = "https://pay.sample-electric.test/bill";

    public static string Bare(string id) => id;
    public static string Url(ReceiptSpec s, string id) => $"{Host}?acc={s.Account}&nid={id}&m=202611";
    public static string Kv(ReceiptSpec s, string id) => $"ACC={s.Account};NID={id};AMT={s.Total:0.00}";
    public static string Json(ReceiptSpec s, string id) => $"{{\"acc\":\"{s.Account}\",\"nid\":\"{id}\",\"amt\":{s.Total:0.00}}}";
    public static string Label(ReceiptSpec s, string id) => $"الرقم القومي العقاري: {id}\nرقم الحساب: {s.Account}";

    // without the number; the URL one carries a long payment reference under a key that is NOT a national-id key
    public static string UrlRef(ReceiptSpec s, string reference) => $"{Host}?acc={s.Account}&ref={reference}&m=202611";
    public static string JsonNoId(ReceiptSpec s) => $"{{\"acc\":\"{s.Account}\",\"meter\":\"{s.Meter}\",\"amt\":{s.Total:0.00}}}";
    public static string KvNoId(ReceiptSpec s) => $"ACC={s.Account};MTR={s.Meter};AMT={s.Total:0.00}";
}
