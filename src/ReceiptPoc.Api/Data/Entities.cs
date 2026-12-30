using ReceiptPoc.Core.Model;

namespace ReceiptPoc.Api.Data;

public enum AssetStatus { Draft, Approved }
public enum EditStatus { Open, Approved, Cancelled }
public enum Cycle { Registration, EditCycle, Reset }
public enum Method { Receipt, Reset }

/// <summary>The asset's name plus the receipt fields. An edit version carries the same fields.</summary>
public abstract class AssetData
{
    public string Name { get; set; } = "";

    public Guid? ReceiptFileId { get; set; }
    public string? QrContent { get; set; }
    public string? NationalId { get; set; }
    public NationalIdStatus NationalIdStatus { get; set; } = NationalIdStatus.NotAttempted;

    /// <summary>A number read from a receipt blocks further receipt uploads until an admin resets it.</summary>
    public bool HasNumber => NationalIdStatus.HasNumber();

    public void ClearNumber(NationalIdStatus status)
    {
        ReceiptFileId = null; QrContent = null; NationalId = null; NationalIdStatus = status;
    }

    public void CopyNumberFrom(AssetData o)
    {
        ReceiptFileId = o.ReceiptFileId; QrContent = o.QrContent; NationalId = o.NationalId; NationalIdStatus = o.NationalIdStatus;
    }
}

public sealed class Asset : AssetData
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public AssetStatus Status { get; set; } = AssetStatus.Draft;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class AssetEdit : AssetData
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AssetId { get; set; }
    public EditStatus Status { get; set; } = EditStatus.Open;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An uploaded file and what the server read from it. The save takes the values from here, never from the browser.</summary>
public sealed class UploadedReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AssetId { get; set; }
    public Guid? EditId { get; set; }
    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public int PageCount { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public string UploadedBy { get; set; } = "demo";
    public bool Consumed { get; set; }

    // ReceiptReadResult
    public string? QrContent { get; set; }
    public string? NationalId { get; set; }
    public NationalIdStatus Status { get; set; }
    public ReadReason Reason { get; set; }
    public long DurationMs { get; set; }
    public string? CandidatesJson { get; set; }
}

/// <summary>Append-only audit log: one row per receipt read or reset. Never edited.</summary>
public sealed class NationalIdAttempt
{
    public long Id { get; set; }
    public Guid AssetId { get; set; }
    public Guid? EditVersionId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string By { get; set; } = "demo";
    public Cycle Cycle { get; set; }
    public Method Method { get; set; }
    public NationalIdStatus Status { get; set; }
    public string? Reason { get; set; }
    public Guid? ReceiptFileId { get; set; }
    public string? NumberFound { get; set; }
    public string? NumberCleared { get; set; }
    public long? DurationMs { get; set; }
    public string? Detail { get; set; }
}
