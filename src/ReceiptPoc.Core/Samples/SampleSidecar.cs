using System.Text.Json;
using System.Text.Json.Serialization;
using ReceiptPoc.Core.Model;

namespace ReceiptPoc.Core.Samples;

/// <summary>What the runner must check for a sample.</summary>
public enum ExpectedOutcome
{
    /// <summary>Exactly this number, status and QR content.</summary>
    Number,
    /// <summary>No number, with this status and reason.</summary>
    NoNumber,
    /// <summary>The correct number, or no number with any reason. A different number is a hard failure.</summary>
    NumberOrNoNumber,
    /// <summary>The file rules refuse the file before reading.</summary>
    Refused,
}

public enum QrExpectation
{
    /// <summary>qrContent must be null.</summary>
    Null,
    /// <summary>qrContent must equal <see cref="SampleExpectation.QrContent"/>.</summary>
    Exact,
    /// <summary>Not checked (degraded samples: the QR may or may not decode).</summary>
    Any,
}

public sealed class SampleExpectation
{
    public ExpectedOutcome Outcome { get; set; }
    public string? NationalId { get; set; }
    public NationalIdStatus? Status { get; set; }
    public ReadReason? Reason { get; set; }
    public QrExpectation Qr { get; set; } = QrExpectation.Any;
    public string? QrContent { get; set; }
    public FileRefusal? Refusal { get; set; }
}

/// <summary>JSON sidecar written next to every generated sample: &lt;file&gt;.expected.json</summary>
public sealed class SampleSidecar
{
    public string Case { get; set; } = "";
    public string Variant { get; set; } = "";
    public string File { get; set; } = "";
    /// <summary>"clean" or "degraded" (for reporting the two groups apart).</summary>
    public string Quality { get; set; } = "clean";
    public SampleExpectation Expected { get; set; } = new();
    /// <summary>Case 16: the runner reads this sample with this time limit instead of the configured one.</summary>
    public double? TimeLimitSecondsOverride { get; set; }
    public string? Notes { get; set; }

    public const string Suffix = ".expected.json";

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
