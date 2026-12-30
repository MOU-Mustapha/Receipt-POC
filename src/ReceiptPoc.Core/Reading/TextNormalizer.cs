using System.Text;
using System.Text.RegularExpressions;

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

    /// <summary>For label matching: digits to 0–9, diacritics and tatweel removed, alef/yaa/taa-marbuta unified, lower case, single spaces.</summary>
    public static string ForLabels(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var raw in Digits(s))
        {
            var ch = raw;
            if (ch is (>= '\u064B' and <= '\u065F') or '\u0670' or '\u0640') continue;
            ch = ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                'ة' => 'ه',
                _ => char.ToLowerInvariant(ch),
            };
            sb.Append(ch);
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }
}
