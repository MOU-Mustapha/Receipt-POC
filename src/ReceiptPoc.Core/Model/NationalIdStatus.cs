namespace ReceiptPoc.Core.Model;

/// <summary>
/// The number's current status on the asset. It also says where a set number came from,
/// so there is no separate source field. Values are fixed by the brief (0–12).
/// </summary>
public enum NationalIdStatus
{
    NotAttempted = 0,
    ReadFromQr = 1,
    ReadFromTextQrWithoutNumber = 2,
    ReadFromTextNoQr = 3,
    NotFoundQrWithoutNumber = 4,
    NotFoundNoQr = 5,
    FailedValidation = 6,
    Conflict = 7,
    ReadFailed = 8,
    FromIntegration = 9,
    IntegrationNotFound = 10,
    IntegrationFailed = 11,
    ResetByAdmin = 12,
}

public static class NationalIdStatusExtensions
{
    /// <summary>A set status (1, 2, 3, 9) blocks receipt uploads and skips the lookup at approval.</summary>
    public static bool HasNumber(this NationalIdStatus s) =>
        s is NationalIdStatus.ReadFromQr
            or NationalIdStatus.ReadFromTextQrWithoutNumber
            or NationalIdStatus.ReadFromTextNoQr
            or NationalIdStatus.FromIntegration;
}
