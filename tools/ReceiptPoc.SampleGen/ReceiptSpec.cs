namespace ReceiptPoc.SampleGen;

/// <summary>A printed national-id line: a label and exactly the text printed after it.</summary>
public sealed record IdLine(string Label, string Printed);

/// <summary>A QR code on the page. Damaged = data area destroyed beyond error correction, finder patterns kept.</summary>
public sealed record QrSpec(string Content, bool Damaged = false);

public enum IdPlacement { InfoBlock, PropertyBox }

/// <summary>Everything drawn on one receipt page. All numbers are stored with 0–9 digits.</summary>
public sealed class ReceiptSpec
{
    public string Company { get; set; } = "شركة الكهرباء النموذجية للتوزيع";
    public string Subscriber { get; set; } = "";
    public string Street { get; set; } = "";
    public string HouseNo { get; set; } = "";
    public string MonthName { get; set; } = "نوفمبر";
    public string Year { get; set; } = "2026";
    public string Account { get; set; } = "";
    public string Meter { get; set; } = "";
    public string SubscriberNo { get; set; } = "";
    public string PaymentCode { get; set; } = "";
    public int PrevReading { get; set; }
    public int CurrReading { get; set; }
    public decimal ConsumptionValue { get; set; }
    public decimal Total { get; set; }
    public string IssueDate { get; set; } = "2026/11/28";

    /// <summary>Print every number on the page with Arabic-Indic digits (case 11).</summary>
    public bool ArabicIndicDigits { get; set; }

    public List<IdLine> IdLines { get; } = new();
    public IdPlacement IdPlacement { get; set; } = IdPlacement.InfoBlock;
    public List<QrSpec> Qrs { get; } = new();
}

/// <summary>One page of a sample: a receipt, or a notice page with no national id (case 13 page 1, case 15 extra pages).</summary>
public abstract record PageSpec;
public sealed record ReceiptPage(ReceiptSpec Spec) : PageSpec;
public sealed record NoticePage(string Account, int Index) : PageSpec;
