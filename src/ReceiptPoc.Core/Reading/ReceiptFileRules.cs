using System.Text;
using PDFtoImage;
using ReceiptPoc.Core.Config;
using ReceiptPoc.Core.Model;
using SkiaSharp;

namespace ReceiptPoc.Core.Reading;

public enum FileKind { Unknown, Pdf, Jpeg, Png }

public sealed record FileCheck(FileRefusal Refusal, FileKind Kind, int PageCount, string? Detail)
{
    public bool Ok => Refusal == FileRefusal.None;
}

/// <summary>The receipt's own file rules. Server-side, by signature (magic bytes), never by extension alone.</summary>
public sealed class ReceiptFileRules(ReceiptOptions o)
{
    public static FileKind Sniff(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 5 && b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F' && b[4] == '-') return FileKind.Pdf;
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return FileKind.Jpeg;
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G' && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return FileKind.Png;
        return FileKind.Unknown;
    }

    public FileCheck Check(byte[] bytes, string fileName)
    {
        FileCheck Refuse(FileRefusal r, string d) => new(r, FileKind.Unknown, 0, d);

        if (bytes.Length == 0) return Refuse(FileRefusal.Empty, "The file is empty.");
        if (bytes.Length > o.MaxSizeBytes) return Refuse(FileRefusal.TooLarge, $"{bytes.Length} bytes; the limit is {o.MaxSizeBytes}.");

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var kind = Sniff(bytes);
        var extKind = ext switch { ".pdf" => FileKind.Pdf, ".jpg" or ".jpeg" or ".jfif" => FileKind.Jpeg, ".png" => FileKind.Png, _ => FileKind.Unknown };
        if (!o.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase) || kind == FileKind.Unknown || kind != extKind)
            return Refuse(FileRefusal.UnsupportedType, $"Extension '{ext}' and content ({kind}) must both be one of {string.Join(", ", o.Extensions)} and agree.");

        if (kind == FileKind.Pdf) return CheckPdf(bytes);
        return CheckImage(bytes, kind);
    }

    private FileCheck CheckPdf(byte[] bytes)
    {
        // An encrypted PDF always has an /Encrypt entry in its trailer (or xref stream dictionary).
        if (Contains(bytes, "/Encrypt"))
            return new(FileRefusal.EncryptedPdf, FileKind.Pdf, 0, "The PDF is encrypted.");
        try
        {
            using var ms = new MemoryStream(bytes);
            var pages = Conversion.GetPageCount(ms, leaveOpen: true);
            if (pages < 1) return new(FileRefusal.Corrupt, FileKind.Pdf, 0, "The PDF has no pages.");
            if (pages > o.MaxPdfPages) return new(FileRefusal.TooManyPages, FileKind.Pdf, pages, $"{pages} pages; the limit is {o.MaxPdfPages}.");
            return new(FileRefusal.None, FileKind.Pdf, pages, null);
        }
        catch (Exception e)
        {
            return new(FileRefusal.Corrupt, FileKind.Pdf, 0, "The PDF cannot be opened: " + e.Message);
        }
    }

    private FileCheck CheckImage(byte[] bytes, FileKind kind)
    {
        // Header only: the size is read without decoding the pixels (decompression-bomb guard).
        using var codec = SKCodec.Create(new SKMemoryStream(bytes));
        if (codec is null) return new(FileRefusal.Corrupt, kind, 0, "The image cannot be opened.");
        var px = (long)codec.Info.Width * codec.Info.Height;
        if (px > o.MaxPixels)
            return new(FileRefusal.TooManyPixels, kind, 1, $"{px / 1_000_000.0:0.0} megapixels; the limit is {o.MaxPixels / 1_000_000.0:0.#}.");
        return new(FileRefusal.None, kind, 1, null);
    }

    private static bool Contains(byte[] hay, string needle)
    {
        var n = Encoding.ASCII.GetBytes(needle);
        return hay.AsSpan().IndexOf(n) >= 0;
    }
}
