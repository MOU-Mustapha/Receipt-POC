namespace ReceiptPoc.Core.Model;

/// <summary>Why a receipt file was refused before reading (case 15).</summary>
public enum FileRefusal
{
    None = 0,
    Empty,
    UnsupportedType,
    TooLarge,
    TooManyPages,
    TooManyPixels,
    EncryptedPdf,
    /// <summary>Assumption: a file whose structure cannot be opened is refused like an encrypted PDF.</summary>
    Corrupt,
}
