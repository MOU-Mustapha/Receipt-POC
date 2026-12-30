using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using ReceiptPoc.Api.Data;
using ReceiptPoc.Api.Services;
using ReceiptPoc.Core.Config;
using ReceiptPoc.Core.Model;
using ReceiptPoc.Core.Reading;

var builder = WebApplication.CreateBuilder(args);
var root = RepoRoot.Find();

// The web app expects the API on 5080: use it unless a launch profile, --urls or ASPNETCORE_URLS says otherwise.
if (string.IsNullOrEmpty(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://localhost:5080");

// Shared reader configuration: pattern, labels, check rule and limits live in config/reader.json (all assumptions).
builder.Configuration.AddJsonFile(Path.Combine(root, "config", "reader.json"), optional: false, reloadOnChange: false);
var nid = builder.Configuration.GetSection(NationalIdOptions.Section).Get<NationalIdOptions>()!;
var rec = builder.Configuration.GetSection(ReceiptOptions.Section).Get<ReceiptOptions>()!;
var dataDir = builder.Configuration["DataDir"] is { Length: > 0 } d ? Path.GetFullPath(d, root) : Path.Combine(root, "data", "receipts");
Directory.CreateDirectory(dataDir);

var stack = ReaderStack.Create(nid, rec, root);
builder.Services.AddSingleton(nid);
builder.Services.AddSingleton(rec);
builder.Services.AddSingleton(stack);
builder.Services.AddSingleton(stack.Reader);
builder.Services.AddSingleton(stack.Rules);
builder.Services.AddSingleton(new NationalIdValidator(nid));
builder.Services.AddDbContext<PocDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddScoped<ReceiptService>();
builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 64 * 1024 * 1024);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 64 * 1024 * 1024);

var app = builder.Build();
app.UseCors();

// Serve the built web app (npm run build in src/ReceiptPoc.Web) so one F5 in Visual Studio runs everything.
var webDist = Path.Combine(root, "src", "ReceiptPoc.Web", "dist");
if (Directory.Exists(webDist))
{
    var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webDist);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
}

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<PocDb>().Database.EnsureCreated();

// Business-rule refusals become a small JSON body the UI can map to a message.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (ApiError e)
    {
        ctx.Response.StatusCode = e.Status;
        await ctx.Response.WriteAsJsonAsync(new { error = e.Code, message = e.Message });
    }
});

// ------------------------------------------------------------------ receipts
var receipts = app.MapGroup("/api/receipts");

receipts.MapGet("/rules", (ReceiptOptions o) =>
    new { extensions = o.Extensions, maxSizeBytes = o.MaxSizeBytes, maxPdfPages = o.MaxPdfPages });

// Upload waits for the read and returns its result. Nothing is saved on the asset at this point.
receipts.MapPost("", async (HttpRequest req, PocDb db, ReceiptService numbers, ReceiptFileRules rules, ReceiptReader reader) =>
{
    var form = await req.ReadFormAsync();
    var file = form.Files.GetFile("file") ?? throw new ApiError(400, "NoFile", "No file was sent.");
    if (!Guid.TryParse(form["assetId"], out var assetId)) throw new ApiError(400, "NoAsset", "assetId is required.");
    Guid? editId = Guid.TryParse(form["editId"], out var e) ? e : null;

    var asset = await db.Assets.FindAsync(assetId) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    AssetData target = asset;
    if (editId is not null)
    {
        var edit = await db.Edits.FirstOrDefaultAsync(x => x.Id == editId && x.AssetId == assetId && x.Status == EditStatus.Open)
                   ?? throw new ApiError(404, "EditNotFound", "No open edit with this id.");
        target = edit;
    }
    else if (asset.Status != AssetStatus.Draft)
        throw new ApiError(409, "NotEditing", "A receipt can be added at registration or inside an edit.");
    if (target.HasNumber || asset.HasNumber)
        throw new ApiError(409, "NumberAlreadySet", "The asset already has a number: a receipt cannot be uploaded.");

    await using var ms = new MemoryStream();
    await file.CopyToAsync(ms);
    var bytes = ms.ToArray();

    var check = rules.Check(bytes, file.FileName);
    if (!check.Ok)
        return Results.Json(new { error = "FileRefused", refusal = check.Refusal.ToString(), message = check.Detail }, statusCode: 422);

    var id = Guid.NewGuid();
    var path = Path.Combine(dataDir, id.ToString("N") + Path.GetExtension(file.FileName).ToLowerInvariant());
    await File.WriteAllBytesAsync(path, bytes);

    var result = await reader.ReadAsync(bytes);
    var r = new UploadedReceipt
    {
        Id = id, AssetId = assetId, EditId = editId, FilePath = path, FileName = Path.GetFileName(file.FileName),
        ContentType = file.ContentType, Size = bytes.Length, PageCount = result.PageCount,
        QrContent = result.QrContent, NationalId = result.NationalId, Status = result.Status, Reason = result.Reason,
        DurationMs = result.DurationMs, CandidatesJson = ReceiptService.CandidatesJson(result.Candidates),
    };
    db.Receipts.Add(r);
    numbers.LogReceiptRead(r, editId is null ? Cycle.Registration : Cycle.EditCycle);
    await db.SaveChangesAsync();

    return Results.Ok(new
    {
        fileId = r.Id, qrContent = r.QrContent, nationalId = r.NationalId,
        status = (int)r.Status, statusName = r.Status.ToString(),
        reason = r.Reason == ReadReason.None ? null : r.Reason.ToString(), durationMs = r.DurationMs,
    });
}).DisableAntiforgery();

// Only an unconsumed file can be deleted (remove / replace before saving).
receipts.MapDelete("/{fileId:guid}", async (Guid fileId, PocDb db) =>
{
    var r = await db.Receipts.FindAsync(fileId) ?? throw new ApiError(404, "ReceiptNotFound", "Receipt file not found.");
    if (r.Consumed) throw new ApiError(409, "ReceiptConsumed", "The receipt was already saved with the asset.");
    db.Receipts.Remove(r);
    await db.SaveChangesAsync();
    try { File.Delete(r.FilePath); } catch (IOException) { /* the row is gone; a stray file is harmless */ }
    return Results.NoContent();
});

// ------------------------------------------------------------------ assets
var assets = app.MapGroup("/api/assets");

assets.MapGet("", async (PocDb db) =>
    (await db.Assets.OrderByDescending(a => a.CreatedAt).ToListAsync()).Select(a => Dto.Asset(a, null)));

assets.MapPost("", async (AssetBody? body, PocDb db) =>
{
    var a = new Asset { Name = body?.Name ?? "" };
    db.Assets.Add(a);
    await db.SaveChangesAsync();
    return Results.Created($"/api/assets/{a.Id}", Dto.Asset(a, null));
});

assets.MapGet("/{id:guid}", async (Guid id, PocDb db) =>
{
    var a = await db.Assets.FindAsync(id);
    if (a is null) return Results.NotFound();
    var activeEdit = await db.Edits.FirstOrDefaultAsync(e => e.AssetId == id && e.Status == EditStatus.Open);
    return Results.Ok(Dto.Asset(a, activeEdit));
});

// Save a draft: only the name and the file id count; a number or QR value in the body is ignored.
assets.MapPut("/{id:guid}", async (Guid id, AssetBody body, PocDb db, ReceiptService numbers) =>
{
    var a = await db.Assets.FindAsync(id) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    if (a.Status != AssetStatus.Draft) throw new ApiError(409, "NotDraft", "An approved asset is changed through an edit cycle.");
    a.Name = body.Name ?? a.Name;
    await numbers.ApplyReceiptAsync(a, a, null, body.ReceiptFileId);
    await db.SaveChangesAsync();
    return Dto.Asset(a, null);
});

assets.MapPost("/{id:guid}/approve", async (Guid id, PocDb db) =>
{
    var a = await db.Assets.FindAsync(id) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    if (a.Status != AssetStatus.Draft) throw new ApiError(409, "NotDraft", "The asset is already approved.");
    a.Status = AssetStatus.Approved;
    await db.SaveChangesAsync();
    return Dto.Asset(a, null);
});

assets.MapPost("/{id:guid}/national-id/reset", async (Guid id, PocDb db, ReceiptService numbers) =>
{
    var a = await db.Assets.FindAsync(id) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    await numbers.ResetAsync(a);
    await db.SaveChangesAsync();
    return Dto.Asset(a, null);
});

assets.MapGet("/{id:guid}/national-id/attempts", async (Guid id, PocDb db) =>
    (await db.Attempts.Where(x => x.AssetId == id).OrderByDescending(x => x.At).ThenByDescending(x => x.Id).ToListAsync())
    .Select(x => new
    {
        x.Id, x.AssetId, x.EditVersionId, x.At, x.By, cycle = x.Cycle.ToString(), method = x.Method.ToString(),
        status = (int)x.Status, statusName = x.Status.ToString(), x.Reason, x.ReceiptFileId,
        x.NumberFound, x.NumberCleared, x.DurationMs, x.Detail,
    }));

// ------------------------------------------------------------------ edit cycle (one kind of edit; no permissions in the POC)
assets.MapPost("/{id:guid}/edits", async (Guid id, PocDb db) =>
{
    var a = await db.Assets.FindAsync(id) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    if (a.Status != AssetStatus.Approved) throw new ApiError(409, "NotApproved", "Only an approved asset can be edited.");
    if (await db.Edits.AnyAsync(e => e.AssetId == id && e.Status == EditStatus.Open))
        throw new ApiError(409, "EditActive", "The asset already has an open edit.");
    var e = new AssetEdit { AssetId = id, Name = a.Name };
    e.CopyNumberFrom(a);
    db.Edits.Add(e);
    await db.SaveChangesAsync();
    return Results.Created($"/api/edits/{e.Id}", Dto.Edit(e));
});

var edits = app.MapGroup("/api/edits");

edits.MapGet("/{id:guid}", async (Guid id, PocDb db) =>
    await db.Edits.FindAsync(id) is { } e ? Results.Ok(Dto.Edit(e)) : Results.NotFound());

edits.MapPut("/{id:guid}", async (Guid id, AssetBody body, PocDb db, ReceiptService numbers) =>
{
    var e = await OpenEdit(db, id);
    var a = await db.Assets.FindAsync(e.AssetId) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    e.Name = body.Name ?? e.Name;
    await numbers.ApplyReceiptAsync(e, a, e.Id, body.ReceiptFileId);
    await db.SaveChangesAsync();
    return Dto.Edit(e);
});

// The edit's values are copied to the asset.
edits.MapPost("/{id:guid}/approve", async (Guid id, PocDb db) =>
{
    var e = await OpenEdit(db, id);
    var a = await db.Assets.FindAsync(e.AssetId) ?? throw new ApiError(404, "AssetNotFound", "Asset not found.");
    a.Name = e.Name;
    a.CopyNumberFrom(e);
    e.Status = EditStatus.Approved;
    await db.SaveChangesAsync();
    return Dto.Asset(a, null);
});

// Cancelled: the asset is untouched and the edit's result is dropped.
edits.MapPost("/{id:guid}/cancel", async (Guid id, PocDb db) =>
{
    var e = await OpenEdit(db, id);
    e.Status = EditStatus.Cancelled;
    await db.SaveChangesAsync();
    return Dto.Edit(e);
});

static async Task<AssetEdit> OpenEdit(PocDb db, Guid id)
{
    var e = await db.Edits.FindAsync(id) ?? throw new ApiError(404, "EditNotFound", "Edit not found.");
    if (e.Status != EditStatus.Open) throw new ApiError(409, "EditNotOpen", $"The edit is {e.Status}.");
    return e;
}

app.Run();

// ------------------------------------------------------------------ shapes
/// <summary>Only these properties are read from the body. Anything else (a number, QR content) is ignored.</summary>
public sealed record AssetBody(string? Name, Guid? ReceiptFileId);

public static class Dto
{
    public static object Asset(Asset a, AssetEdit? activeEdit) => new
    {
        a.Id, status = a.Status.ToString(), a.Name,
        a.ReceiptFileId, a.QrContent, a.NationalId,
        nationalIdStatus = (int)a.NationalIdStatus, nationalIdStatusName = a.NationalIdStatus.ToString(),
        canUploadReceipt = !a.HasNumber, activeEditId = activeEdit?.Id, a.CreatedAt,
    };

    public static object Edit(AssetEdit e) => new
    {
        e.Id, e.AssetId, status = e.Status.ToString(), e.Name,
        e.ReceiptFileId, e.QrContent, e.NationalId,
        nationalIdStatus = (int)e.NationalIdStatus, nationalIdStatusName = e.NationalIdStatus.ToString(),
        canUploadReceipt = !e.HasNumber && e.Status == EditStatus.Open, e.CreatedAt,
    };
}

public partial class Program;
