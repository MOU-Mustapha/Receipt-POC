namespace ReceiptPoc.Core.Model;

/// <summary>
/// Why a receipt read produced no number. Detail for diagnostics and the attempts log;
/// the status gives the outcome (mapping in <see cref="ReadReasonExtensions.ToStatus"/>).
/// </summary>
public enum ReadReason
{
    None = 0,
    NoQrAndNoTextMatch,
    QrUnreadable,
    QrWithoutNumber,
    TextMatchFailedValidation,
    SeveralCandidates,
    TimedOut,
    /// <summary>ASSUMPTION: added to the brief's list; status 8 also covers "the read errored".</summary>
    ReadError,
}

public static class ReadReasonExtensions
{
    /// <summary>Brief: QrWithoutNumber → 4, NoQrAndNoTextMatch → 5, TextMatchFailedValidation → 6,
    /// SeveralCandidates → 7, QrUnreadable and TimedOut → 8.</summary>
    public static NationalIdStatus ToStatus(this ReadReason r) => r switch
    {
        ReadReason.QrWithoutNumber => NationalIdStatus.NotFoundQrWithoutNumber,
        ReadReason.NoQrAndNoTextMatch => NationalIdStatus.NotFoundNoQr,
        ReadReason.TextMatchFailedValidation => NationalIdStatus.FailedValidation,
        ReadReason.SeveralCandidates => NationalIdStatus.Conflict,
        ReadReason.QrUnreadable or ReadReason.TimedOut or ReadReason.ReadError => NationalIdStatus.ReadFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(r), r, "No status for this reason"),
    };
}
