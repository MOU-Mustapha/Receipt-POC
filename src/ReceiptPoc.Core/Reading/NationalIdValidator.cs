using System.Text.RegularExpressions;
using ReceiptPoc.Core.Config;

namespace ReceiptPoc.Core.Reading;

/// <summary>Format and check rules, from configuration. A candidate is digits only (already normalised).</summary>
public sealed class NationalIdValidator
{
    private readonly Regex _pattern;
    private readonly string _checkRule;

    public NationalIdValidator(NationalIdOptions o)
    {
        _pattern = new Regex(o.Pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        _checkRule = o.CheckRule?.Trim() ?? "None";
        if (!_checkRule.Equals("None", StringComparison.OrdinalIgnoreCase) && !_checkRule.Equals("Luhn", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unknown NationalId:CheckRule '{o.CheckRule}'. Known: None, Luhn (placeholder).");
    }

    public bool IsValid(string candidate)
    {
        if (string.IsNullOrEmpty(candidate) || !candidate.All(char.IsAsciiDigit)) return false;
        if (!_pattern.IsMatch(candidate)) return false;
        return _checkRule.Equals("None", StringComparison.OrdinalIgnoreCase) || Luhn(candidate);
    }

    private static bool Luhn(string s)
    {
        var sum = 0;
        for (int i = s.Length - 1, alt = 0; i >= 0; i--, alt ^= 1)
        {
            var d = s[i] - '0';
            if (alt == 1) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
        }
        return sum % 10 == 0;
    }
}
