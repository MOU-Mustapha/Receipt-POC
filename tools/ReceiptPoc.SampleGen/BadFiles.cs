using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using ReceiptPoc.Core.Model;
using ReceiptPoc.Core.Samples;
using SkiaSharp;

namespace ReceiptPoc.SampleGen;

/// <summary>Case 15: files the rules must refuse before any reading starts.</summary>
public sealed class BadFiles(Render render, Action<string, string, string, SampleExpectation, string> write)
{
    private static SampleExpectation Refused(FileRefusal r) => new() { Outcome = ExpectedOutcome.Refused, Refusal = r };

    public void Generate(string dir)
    {
        var f = new Fake(new Random(15_000));
        var s = f.Receipt();
        s.IdLines.Add(new IdLine(Cases.Label1, f.NationalId()));
        var page = new ReceiptPage(s);

        // wrong type: text named .png
        File.WriteAllText(Path.Combine(dir, "text-as.png"), "this is not an image, only text with a .png extension");
        write(dir, "text-as.png", "text-as-png", Refused(FileRefusal.UnsupportedType), "Plain text with a .png extension (signature check)");

        // wrong type: GIF (1x1)
        File.WriteAllBytes(Path.Combine(dir, "receipt.gif"), Convert.FromHexString(
            "47494638396101000100800000000000FFFFFF21F90401000000002C00000000010001000002024401003B"));
        write(dir, "receipt.gif", "gif", Refused(FileRefusal.UnsupportedType), "GIF is not an accepted type");

        // wrong type: WebP receipt
        using (var bmp = render.Raster(page, 150, 1))
            Render.Save(bmp, Path.Combine(dir, "receipt.webp"), 80);
        write(dir, "receipt.webp", "webp", Refused(FileRefusal.UnsupportedType), "A real receipt image, but WebP is not accepted");

        // wrong type: a PDF named .jpg (extension and signature disagree)
        render.VectorPdf(Path.Combine(dir, "pdf-as.jpg"), [page], 1);
        write(dir, "pdf-as.jpg", "pdf-as-jpg", Refused(FileRefusal.UnsupportedType),
            "ASSUMPTION: extension and signature must agree; a PDF named .jpg is refused");

        // too large: incompressible noise PNG over 5 MB
        using (var noise = new SKBitmap(1500, 1500, SKColorType.Rgba8888, SKAlphaType.Opaque))
        {
            var rnd = new Random(15);
            var px = new SKColor[noise.Width * noise.Height];
            for (var i = 0; i < px.Length; i++)
                px[i] = new SKColor((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256));
            noise.Pixels = px;
            Render.Save(noise, Path.Combine(dir, "too-large.png"));
        }
        write(dir, "too-large.png", "too-large", Refused(FileRefusal.TooLarge), "Over the 5 MB limit");

        // too many pixels: 8000 x 6000 = 48 MP, small file
        using (var huge = new SKBitmap(8000, 6000, SKColorType.Gray8, SKAlphaType.Opaque))
        {
            using var c = new SKCanvas(huge);
            c.Clear(SKColors.White);
            using var small = render.Raster(page, 100, 1);
            using var img = SKImage.FromBitmap(small);
            c.DrawImage(img, 100, 100, Render.Smooth);
            c.Flush();
            Render.Save(huge, Path.Combine(dir, "too-many-pixels.png"));
        }
        write(dir, "too-many-pixels.png", "too-many-pixels", Refused(FileRefusal.TooManyPixels),
            "48 megapixels in a small file (decompression-bomb guard, limit 40 MP)");

        // too many pages
        render.VectorPdf(Path.Combine(dir, "three-pages.pdf"),
            [new NoticePage(s.Account, 1), page, new NoticePage(s.Account, 3)], 1);
        write(dir, "three-pages.pdf", "three-pages", Refused(FileRefusal.TooManyPages), "3 pages, limit 2");

        // encrypted PDFs
        var plain = Path.Combine(Path.GetTempPath(), $"rp-plain-{Guid.NewGuid():N}.pdf");
        render.VectorPdf(plain, [page], 1);
        Encrypt(plain, Path.Combine(dir, "encrypted-user-password.pdf"), user: "1234", owner: "owner-secret");
        write(dir, "encrypted-user-password.pdf", "encrypted-user", Refused(FileRefusal.EncryptedPdf), "Needs a password to open");
        Encrypt(plain, Path.Combine(dir, "encrypted-owner-only.pdf"), user: null, owner: "owner-secret");
        write(dir, "encrypted-owner-only.pdf", "encrypted-owner", Refused(FileRefusal.EncryptedPdf),
            "Opens without a password but is encrypted (permissions only); the brief refuses any encrypted PDF");

        // empty and truncated
        File.WriteAllBytes(Path.Combine(dir, "empty.pdf"), []);
        write(dir, "empty.pdf", "empty", Refused(FileRefusal.Empty), "0 bytes");
        var bytes = File.ReadAllBytes(plain);
        File.WriteAllBytes(Path.Combine(dir, "truncated.pdf"), bytes[..(bytes.Length * 2 / 5)]);
        write(dir, "truncated.pdf", "truncated", Refused(FileRefusal.Corrupt),
            "ASSUMPTION: a PDF that cannot be opened is refused at upload (Corrupt)");
        File.Delete(plain);
    }

    private static void Encrypt(string src, string dst, string? user, string owner)
    {
        using var doc = PdfReader.Open(src, PdfDocumentOpenMode.Modify);
        if (user is not null) doc.SecuritySettings.UserPassword = user;
        doc.SecuritySettings.OwnerPassword = owner;
        doc.SecuritySettings.PermitModifyDocument = false;
        doc.Save(dst);
    }
}
