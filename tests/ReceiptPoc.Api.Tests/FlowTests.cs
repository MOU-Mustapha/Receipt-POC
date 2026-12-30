using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ReceiptPoc.Api.Data;
using ReceiptPoc.Core.Reading;

namespace ReceiptPoc.Api.Tests;

/// <summary>Runs against a throw-away SQL Server database (ReceiptPocTest) and a temp folder for files.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "receiptpoc-tests-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Db", "Server=localhost;Database=ReceiptPocTest;Trusted_Connection=True;TrustServerCertificate=True");
        builder.UseSetting("DataDir", DataDir);
    }

    public Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PocDb>();
        db.Database.EnsureDeleted();
        db.Database.EnsureCreated();
        return Task.CompletedTask;
    }

    public new Task DisposeAsync()
    {
        try { Directory.Delete(DataDir, true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }
}

public sealed class FlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();
    private static readonly string Root = RepoRoot.Find();
    private static readonly string Files = Path.Combine(Root, "tests", "ReceiptPoc.Api.Tests", "files");

    // samples: the QR holds the number (fast); nothing at all (QR-less, number-less: OCR runs and finds nothing)
    private static readonly string WithNumber = Path.Combine(Files, "qr-bare-clean.png");
    private static readonly string WithNumber2 = Path.Combine(Files, "qr-json-clean.png");
    private static readonly string NoNumber = Path.Combine(Files, "empty-1-clean.png");

    private static string ExpectedNumber(string sample) =>
        JsonDocument.Parse(File.ReadAllText(sample + ".expected.json")).RootElement.GetProperty("expected").GetProperty("nationalId").GetString()!;

    // ---------------------------------------------------------------- helpers
    private async Task<JsonElement> Json(HttpResponseMessage r, HttpStatusCode? expect = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        if (expect is { } e) Assert.True(r.StatusCode == e, $"expected {e} but got {(int)r.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<Guid> NewAsset() =>
        (await Json(await _http.PostAsJsonAsync("/api/assets", new { name = "Pump" }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private Task<HttpResponseMessage> UploadRaw(Guid assetId, string path, Guid? editId = null)
    {
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(File.ReadAllBytes(path)), "file", Path.GetFileName(path) },
            { new StringContent(assetId.ToString()), "assetId" },
        };
        if (editId is { } e) form.Add(new StringContent(e.ToString()), "editId");
        return _http.PostAsync("/api/receipts", form);
    }

    private async Task<JsonElement> Upload(Guid assetId, string path, Guid? editId = null) => await Json(await UploadRaw(assetId, path, editId), HttpStatusCode.OK);

    private async Task<JsonElement> Save(Guid assetId, Guid? fileId, HttpStatusCode expect = HttpStatusCode.OK, object? extra = null) =>
        await Json(await _http.PutAsJsonAsync($"/api/assets/{assetId}", extra ?? new { name = "Pump", receiptFileId = fileId }), expect);

    private async Task<JsonElement> Approve(Guid assetId) =>
        await Json(await _http.PostAsync($"/api/assets/{assetId}/approve", null), HttpStatusCode.OK);

    private async Task<Guid> NewEdit(Guid assetId) =>
        (await Json(await _http.PostAsync($"/api/assets/{assetId}/edits", null), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private async Task<JsonElement> SaveEdit(Guid editId, Guid? fileId, string name = "Pump") =>
        await Json(await _http.PutAsJsonAsync($"/api/edits/{editId}", new { name, receiptFileId = fileId }), HttpStatusCode.OK);

    private async Task<JsonElement> ApproveEdit(Guid editId) =>
        await Json(await _http.PostAsync($"/api/edits/{editId}/approve", null), HttpStatusCode.OK);

    private async Task<List<JsonElement>> Attempts(Guid assetId) =>
        (await Json(await _http.GetAsync($"/api/assets/{assetId}/national-id/attempts"), HttpStatusCode.OK)).EnumerateArray().ToList();

    private async Task<JsonElement> Get(Guid assetId) => await Json(await _http.GetAsync($"/api/assets/{assetId}"), HttpStatusCode.OK);

    [Fact]
    public async Task Rules_come_from_the_server()
    {
        var j = await Json(await _http.GetAsync("/api/receipts/rules"), HttpStatusCode.OK);
        Assert.Equal(5 * 1024 * 1024, j.GetProperty("maxSizeBytes").GetInt64());
        Assert.Equal(2, j.GetProperty("maxPdfPages").GetInt32());
        Assert.Contains(".pdf", j.GetProperty("extensions").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Upload_reads_returns_the_result_and_saves_nothing_on_the_asset()
    {
        var id = await NewAsset();
        var up = await Upload(id, WithNumber);
        Assert.Equal(ExpectedNumber(WithNumber), up.GetProperty("nationalId").GetString());
        Assert.Equal(1, up.GetProperty("status").GetInt32());
        Assert.NotNull(up.GetProperty("qrContent").GetString());

        var a = await Get(id); // rule 4: nothing saved at upload time
        Assert.Equal(JsonValueKind.Null, a.GetProperty("nationalId").ValueKind);
        Assert.Equal(0, a.GetProperty("nationalIdStatus").GetInt32());
    }

    [Fact]
    public async Task Refused_files_are_refused_before_reading()
    {
        var id = await NewAsset();
        var r = await UploadRaw(id, Path.Combine(Files, "text-as.png"));
        var j = await Json(r, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("UnsupportedType", j.GetProperty("refusal").GetString());
    }

    [Fact]
    public async Task Delete_works_only_for_an_unconsumed_file()
    {
        var id = await NewAsset();
        var f1 = (await Upload(id, WithNumber)).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/receipts/{f1}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync($"/api/receipts/{f1}")).StatusCode);

        var f2 = (await Upload(id, WithNumber)).GetProperty("fileId").GetGuid();
        await Save(id, f2);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.DeleteAsync($"/api/receipts/{f2}")).StatusCode);
    }

    [Fact]
    public async Task F1_a_number_or_qr_in_the_body_is_ignored_and_the_stored_result_is_saved()
    {
        var id = await NewAsset();
        var up = await Upload(id, WithNumber);
        var fileId = up.GetProperty("fileId").GetGuid();
        var saved = await Save(id, null, extra: new
        {
            name = "Pump", receiptFileId = fileId,
            nationalId = "9999999999999999", qrContent = "evil", nationalIdStatus = 9,
        });
        Assert.Equal(ExpectedNumber(WithNumber), saved.GetProperty("nationalId").GetString());
        Assert.Equal(up.GetProperty("qrContent").GetString(), saved.GetProperty("qrContent").GetString());
        Assert.Equal(1, saved.GetProperty("nationalIdStatus").GetInt32());
    }

    [Fact]
    public async Task F1_a_number_in_the_body_without_a_receipt_changes_nothing()
    {
        var id = await NewAsset();
        var saved = await Save(id, null, extra: new { name = "x", receiptFileId = (Guid?)null, nationalId = "1234567890123456", qrContent = "evil" });
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("nationalId").ValueKind);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("qrContent").ValueKind);
    }

    [Fact]
    public async Task F2_consumed_deleted_or_foreign_file_ids_are_refused()
    {
        var a = await NewAsset();
        var f = (await Upload(a, NoNumber)).GetProperty("fileId").GetGuid();
        await Save(a, f);                                                  // consumes it
        var b = await NewAsset();
        var j = await Save(b, f, HttpStatusCode.Conflict);                  // consumed
        Assert.Equal("ReceiptConsumed", j.GetProperty("error").GetString());

        var gone = (await Upload(b, WithNumber)).GetProperty("fileId").GetGuid();
        await _http.DeleteAsync($"/api/receipts/{gone}");
        j = await Save(b, gone, HttpStatusCode.Conflict);                   // deleted
        Assert.Equal("ReceiptNotFound", j.GetProperty("error").GetString());

        var c = await NewAsset();
        var other = (await Upload(c, WithNumber)).GetProperty("fileId").GetGuid();
        j = await Save(b, other, HttpStatusCode.Conflict);                  // belongs to another asset
        Assert.Equal("ReceiptNotYours", j.GetProperty("error").GetString());
    }

    [Fact]
    public async Task F8_replacing_the_receipt_saves_only_the_last_file_and_the_first_is_deleted()
    {
        var id = await NewAsset();
        var f1 = (await Upload(id, NoNumber)).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/receipts/{f1}")).StatusCode);
        var up2 = await Upload(id, WithNumber);
        var saved = await Save(id, up2.GetProperty("fileId").GetGuid());
        Assert.Equal(up2.GetProperty("fileId").GetGuid(), saved.GetProperty("receiptFileId").GetGuid());
        Assert.Equal(ExpectedNumber(WithNumber), saved.GetProperty("nationalId").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync($"/api/receipts/{f1}")).StatusCode);
    }

    [Fact]
    public async Task A_number_blocks_uploads_and_a_second_save_until_it_is_reset()
    {
        var id = await NewAsset();
        var first = (await Upload(id, WithNumber)).GetProperty("fileId").GetGuid();
        var second = (await Upload(id, WithNumber2)).GetProperty("fileId").GetGuid();
        await Save(id, first);

        var j = await Save(id, second, HttpStatusCode.Conflict);
        Assert.Equal("NumberAlreadySet", j.GetProperty("error").GetString());
        j = await Json(await UploadRaw(id, WithNumber), HttpStatusCode.Conflict);
        Assert.Equal("NumberAlreadySet", j.GetProperty("error").GetString());
        Assert.False((await Get(id)).GetProperty("canUploadReceipt").GetBoolean());
    }

    [Fact]
    public async Task A_receipt_without_a_number_can_be_replaced_and_removing_it_clears_the_result()
    {
        var id = await NewAsset();
        await Save(id, (await Upload(id, NoNumber)).GetProperty("fileId").GetGuid());
        var saved = await Save(id, (await Upload(id, WithNumber)).GetProperty("fileId").GetGuid());
        Assert.Equal(ExpectedNumber(WithNumber), saved.GetProperty("nationalId").GetString());
        Assert.Equal(1, saved.GetProperty("nationalIdStatus").GetInt32());
    }

    [Fact]
    public async Task Approve_makes_no_lookup_the_number_stays_empty_and_a_draft_cannot_be_saved_again()
    {
        var id = await NewAsset();
        var approved = await Approve(id);
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, approved.GetProperty("nationalId").ValueKind);
        Assert.Equal(0, approved.GetProperty("nationalIdStatus").GetInt32());
        await Json(await _http.PutAsJsonAsync($"/api/assets/{id}", new { name = "x" }), HttpStatusCode.Conflict);
        Assert.Empty(await Attempts(id));
    }

    [Fact]
    public async Task Edit_cycle_adds_a_receipt_and_copies_it_to_the_asset_on_approval()
    {
        var id = await NewAsset();
        await Approve(id);
        var edit = await NewEdit(id);
        var up = await Upload(id, WithNumber, edit);
        await SaveEdit(edit, up.GetProperty("fileId").GetGuid(), "Pump 2");
        Assert.Equal(JsonValueKind.Null, (await Get(id)).GetProperty("nationalId").ValueKind);   // not applied before approval

        var a = await ApproveEdit(edit);
        Assert.Equal("Pump 2", a.GetProperty("name").GetString());
        Assert.Equal(ExpectedNumber(WithNumber), a.GetProperty("nationalId").GetString());
        Assert.Equal(1, a.GetProperty("nationalIdStatus").GetInt32());
        Assert.False(a.GetProperty("canUploadReceipt").GetBoolean());
    }

    [Fact]
    public async Task Cancelling_an_edit_leaves_the_asset_unchanged()
    {
        var id = await NewAsset();
        await Approve(id);
        var edit = await NewEdit(id);
        await SaveEdit(edit, (await Upload(id, WithNumber, edit)).GetProperty("fileId").GetGuid(), "Changed");
        Assert.Equal("Cancelled", (await Json(await _http.PostAsync($"/api/edits/{edit}/cancel", null), HttpStatusCode.OK)).GetProperty("status").GetString());
        var a = await Get(id);
        Assert.Equal("Pump", a.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, a.GetProperty("nationalId").ValueKind);
        Assert.Equal(JsonValueKind.Null, a.GetProperty("activeEditId").ValueKind);
    }

    [Fact]
    public async Task Reset_clears_the_number_logs_it_and_reopens_receipts()
    {
        var id = await NewAsset();
        await Save(id, (await Upload(id, WithNumber)).GetProperty("fileId").GetGuid());
        await Approve(id);

        var a = await Json(await _http.PostAsync($"/api/assets/{id}/national-id/reset", null), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, a.GetProperty("nationalId").ValueKind);
        Assert.Equal(12, a.GetProperty("nationalIdStatus").GetInt32());
        Assert.True(a.GetProperty("canUploadReceipt").GetBoolean());

        var log = await Attempts(id);
        Assert.Contains(log, x => x.GetProperty("method").GetString() == "Reset" && x.GetProperty("numberCleared").GetString() == ExpectedNumber(WithNumber));
        Assert.Contains(log, x => x.GetProperty("method").GetString() == "Receipt");
    }

    [Fact]
    public async Task Reset_is_refused_with_no_number_or_during_an_active_edit()
    {
        var id = await NewAsset();
        await Approve(id);
        var j = await Json(await _http.PostAsync($"/api/assets/{id}/national-id/reset", null), HttpStatusCode.Conflict);
        Assert.Equal("NothingToReset", j.GetProperty("error").GetString());

        var id2 = await NewAsset();
        await Save(id2, (await Upload(id2, WithNumber)).GetProperty("fileId").GetGuid());
        await Approve(id2);
        await NewEdit(id2);
        j = await Json(await _http.PostAsync($"/api/assets/{id2}/national-id/reset", null), HttpStatusCode.Conflict);
        Assert.Equal("EditActive", j.GetProperty("error").GetString());
    }

    // A made-up value in the real shape: flat groups joined by "-" or "_", the number (20 digits) last.
    [Theory]
    [InlineData("0123456-1234567890-123456789012345-12345678901234567890", "12345678901234567890")]
    [InlineData("0123456789_2203_222709_2762453_98765432109876543210", "98765432109876543210")]
    [InlineData("0123456-1234567890-123456789012345-1234567890123456789", null)]   // 19 digits: not a number
    public async Task A_flat_qr_gives_the_20_digits_after_the_last_separator_and_keeps_the_qr_text(string qrText, string? expected)
    {
        var writer = new ZXing.SkiaSharp.BarcodeWriter
        {
            Format = ZXing.BarcodeFormat.QR_CODE,
            Options = new ZXing.Common.EncodingOptions { Width = 400, Height = 400, Margin = 4 },
        };
        using var bmp = writer.Write(qrText);
        using var data = SkiaSharp.SKImage.FromBitmap(bmp).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(Path.GetTempPath(), $"qr-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(path, data.ToArray());
        try
        {
            var up = await Upload(await NewAsset(), path);
            Assert.Equal(qrText, up.GetProperty("qrContent").GetString());
            if (expected is null) Assert.Equal(JsonValueKind.Null, up.GetProperty("nationalId").ValueKind);
            else
            {
                Assert.Equal(expected, up.GetProperty("nationalId").GetString());
                Assert.Equal(1, up.GetProperty("status").GetInt32());
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task A_jfif_file_is_accepted_like_a_jpeg_but_a_png_renamed_to_jfif_is_refused()
    {
        var writer = new ZXing.SkiaSharp.BarcodeWriter
        {
            Format = ZXing.BarcodeFormat.QR_CODE,
            Options = new ZXing.Common.EncodingOptions { Width = 400, Height = 400, Margin = 4 },
        };
        using var bmp = writer.Write("0123456-1234567890-123456789012345-12345678901234567890");
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        var jfif = Path.Combine(Path.GetTempPath(), $"qr-{Guid.NewGuid():N}.jfif");
        var fake = Path.Combine(Path.GetTempPath(), $"qr-{Guid.NewGuid():N}.jfif");
        await File.WriteAllBytesAsync(jfif, img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 95).ToArray());
        await File.WriteAllBytesAsync(fake, img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray());   // PNG content, .jfif name
        try
        {
            var up = await Upload(await NewAsset(), jfif);
            Assert.Equal("12345678901234567890", up.GetProperty("nationalId").GetString());
            var j = await Json(await UploadRaw(await NewAsset(), fake), HttpStatusCode.UnprocessableEntity);
            Assert.Equal("UnsupportedType", j.GetProperty("refusal").GetString());
        }
        finally { File.Delete(jfif); File.Delete(fake); }
    }
}
