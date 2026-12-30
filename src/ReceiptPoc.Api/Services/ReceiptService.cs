using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ReceiptPoc.Api.Data;
using ReceiptPoc.Core.Model;
using ReceiptPoc.Core.Reading;

namespace ReceiptPoc.Api.Services;

public sealed class ApiError(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>
/// The receipt rules: saving a receipt result and reset. Every receipt read and reset adds one row to the log.
/// The browser never supplies a number or QR content: they are copied from the stored <see cref="UploadedReceipt"/>.
/// </summary>
public sealed class ReceiptService(PocDb db)
{
    private const string By = "demo";

    /// <summary><paramref name="target"/> is the asset or the open edit.</summary>
    public async Task ApplyReceiptAsync(AssetData target, Asset asset, Guid? editId, Guid? receiptFileId)
    {
        if (receiptFileId is null)
        {
            // A receipt result without a number is dropped when the receipt is removed; a set number is never cleared this way.
            if (target.ReceiptFileId is not null && !target.HasNumber)
                target.ClearNumber(NationalIdStatus.NotAttempted);
            return;
        }

        if (target.ReceiptFileId == receiptFileId) return; // already saved

        if (target.HasNumber)
            throw new ApiError(409, "NumberAlreadySet", "The asset already has a number: a receipt cannot be saved.");

        var r = await db.Receipts.FirstOrDefaultAsync(x => x.Id == receiptFileId)
                ?? throw new ApiError(409, "ReceiptNotFound", "The receipt file does not exist (it may have been deleted).");
        if (r.Consumed) throw new ApiError(409, "ReceiptConsumed", "The receipt file was already used.");
        if (r.AssetId != asset.Id || r.EditId != editId)
            throw new ApiError(409, "ReceiptNotYours", "The receipt file does not belong to this asset.");

        target.ReceiptFileId = r.Id;
        target.QrContent = r.QrContent;
        target.NationalId = r.NationalId;
        target.NationalIdStatus = r.Status;
        r.Consumed = true;
    }

    public void LogReceiptRead(UploadedReceipt r, Cycle cycle) =>
        db.Attempts.Add(new NationalIdAttempt
        {
            AssetId = r.AssetId, EditVersionId = r.EditId, By = By, Cycle = cycle, Method = Method.Receipt,
            Status = r.Status, Reason = r.Reason == ReadReason.None ? null : r.Reason.ToString(),
            ReceiptFileId = r.Id, NumberFound = r.NationalId, DurationMs = r.DurationMs,
        });

    /// <summary>Clears number, QR content and receipt link; status 12. Admin action, applies at once.</summary>
    public async Task ResetAsync(Asset a)
    {
        if (a.Status != AssetStatus.Approved || !a.HasNumber)
            throw new ApiError(409, "NothingToReset", "Reset is offered only on an approved asset that has a number.");
        if (await db.Edits.AnyAsync(e => e.AssetId == a.Id && e.Status == EditStatus.Open))
            throw new ApiError(409, "EditActive", "Reset is blocked while the asset has an active edit cycle.");

        var cleared = a.NationalId;
        a.ClearNumber(NationalIdStatus.ResetByAdmin);
        db.Attempts.Add(new NationalIdAttempt
        {
            AssetId = a.Id, By = By, Cycle = Cycle.Reset, Method = Method.Reset,
            Status = NationalIdStatus.ResetByAdmin, NumberCleared = cleared,
        });
    }

    public static string? CandidatesJson(IReadOnlyList<string> c) => c.Count == 0 ? null : JsonSerializer.Serialize(c);
}
