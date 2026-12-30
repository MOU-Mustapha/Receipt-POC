namespace ReceiptPoc.Core.Config;

/// <summary>
/// Section "NationalId". ASSUMPTION: every value is a placeholder until the official spec exists.
/// Lists have no defaults here (the configuration binder appends to defaults); see config/reader.json.
/// </summary>
public sealed class NationalIdOptions
{
    public const string Section = "NationalId";

    /// <summary>ASSUMPTION: regex the digits-only number must match. Placeholder, not the official format.</summary>
    public string Pattern { get; set; } = @"^\d{16}$";
    /// <summary>ASSUMPTION: words that mark the number in text (after Arabic normalisation).</summary>
    public List<string> Labels { get; set; } = new();
    /// <summary>ASSUMPTION: labels of numbers that must never be taken.</summary>
    public List<string> ExcludedLabels { get; set; } = new();
    /// <summary>ASSUMPTION: keys that hold the number inside QR content (URL query, key=value, JSON).</summary>
    public List<string> QrKeys { get; set; } = new();
    /// <summary>"None" until the spec is known. "Luhn" exists only as a switchable placeholder.</summary>
    public string CheckRule { get; set; } = "None";
    /// <summary>TEST SWITCH: false skips the pattern and check rule for numbers taken from a QR code (printed text is always validated).</summary>
    public bool ValidateQrFormat { get; set; } = true;
    /// <summary>Real QR codes are flat, separator-joined values (a-b-c-NUMBER). When &gt; 0, the part after the last
    /// "-" or "_" is the number if it is exactly this many digits. 0 turns the rule off.</summary>
    public int QrLastSegmentDigits { get; set; } = 0;
    /// <summary>Digit runs shorter than this next to a label are treated as noise, not as candidates.</summary>
    public int MinCandidateDigits { get; set; } = 8;
}

/// <summary>Section "Receipt".</summary>
public sealed class ReceiptOptions
{
    public const string Section = "Receipt";

    /// <summary>TEST SWITCH: false reads the QR code only; the printed text (OCR) is not read.</summary>
    public bool OcrEnabled { get; set; } = true;
    public double TimeLimitSeconds { get; set; } = 20;
    public int MaxPdfPages { get; set; } = 2;
    public long MaxPixels { get; set; } = 40_000_000;
    public long MaxSizeBytes { get; set; } = 5 * 1024 * 1024;
    public List<string> Extensions { get; set; } = new();
    public int RenderDpi { get; set; } = 300;
    /// <summary>Photos and pages are scaled down to this longest side before processing (speed).</summary>
    public int MaxLongSidePx { get; set; } = 3600;
    /// <summary>Relative paths are resolved from the repository root.</summary>
    public string TessdataPath { get; set; } = "tessdata";
    public string OcrLanguages { get; set; } = "ara+eng";
}
