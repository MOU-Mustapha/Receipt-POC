using System.Text;

namespace ReceiptPoc.Core.Reading;

public static class TextNormalizer
{
    /// <summary>Arabic-Indic (U+0660–0669) and Persian (U+06F0–06F9) digits to 0–9.</summary>
    public static string Digits(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
            sb.Append(ch switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
                _ => ch,
            });
        return sb.ToString();
    }
}
