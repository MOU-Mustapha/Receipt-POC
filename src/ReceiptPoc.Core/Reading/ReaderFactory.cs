using ReceiptPoc.Core.Config;

namespace ReceiptPoc.Core.Reading;

/// <summary>Builds the whole reading stack from the options (the API wires the same classes through DI).</summary>
public sealed class ReaderStack
{
    public required NationalIdOptions NationalId { get; init; }
    public required ReceiptOptions Receipt { get; init; }
    public required ReceiptFileRules Rules { get; init; }
    public required ReceiptReader Reader { get; init; }

    public static ReaderStack Create(NationalIdOptions nid, ReceiptOptions receipt)
    {
        var validator = new NationalIdValidator(nid);
        var extractor = new NationalIdExtractor(nid, validator);
        var reader = new ReceiptReader(receipt, new DocumentRenderer(receipt), new QrReader(), extractor);
        return new ReaderStack { NationalId = nid, Receipt = receipt, Rules = new ReceiptFileRules(receipt), Reader = reader };
    }
}

public static class RepoRoot
{
    public static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ReceiptPoc.slnx"))) return d.FullName;
        throw new InvalidOperationException("ReceiptPoc.slnx not found above " + AppContext.BaseDirectory);
    }
}
