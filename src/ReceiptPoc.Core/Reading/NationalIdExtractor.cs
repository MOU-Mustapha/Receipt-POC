using System.Text.Json;
using System.Text.RegularExpressions;
using ReceiptPoc.Core.Config;

namespace ReceiptPoc.Core.Reading;

/// <summary>Candidates found in the QR text. Valid = passed the validator; Invalid = a keyed value that did not.</summary>
public sealed record Extraction(IReadOnlyList<string> Valid, IReadOnlyList<string> Invalid)
{
    public static readonly Extraction Empty = new([], []);
}

/// <summary>
/// Finds the candidate number in QR text. Real QR codes are flat values joined by "-" or "_" (a-b-c-NUMBER); the others are kept
/// for the formats a QR can carry: the whole text, JSON or a URL query or key=value list with a configured key.
/// It never takes a number that is not in one of these places.
/// </summary>
public sealed class NationalIdExtractor
{
    private readonly NationalIdOptions _o;
    private readonly NationalIdValidator _validator;
    private readonly HashSet<string> _keys;

    public NationalIdExtractor(NationalIdOptions o, NationalIdValidator validator)
    {
        _o = o;
        _validator = validator;
        _keys = new HashSet<string>(o.QrKeys.Select(k => k.Trim()), StringComparer.OrdinalIgnoreCase);
    }

    private static string DigitsOnly(string run) => new(run.Where(char.IsAsciiDigit).ToArray());

    public Extraction FromQr(string qrText)
    {
        var valid = new List<string>();
        var invalid = new List<string>();
        void Add(string digitsOrRaw)
        {
            var d = DigitsOnly(digitsOrRaw);
            if (d.Length < _o.MinCandidateDigits) return;
            if (!_o.ValidateQrFormat || _validator.IsValid(d)) { if (!valid.Contains(d)) valid.Add(d); }
            else if (!invalid.Contains(d)) invalid.Add(d);
        }

        var text = TextNormalizer.Digits(qrText).Trim();

        // 1. the whole text is just the number (digits with optional spaces/dashes). Not when it is a flat
        //    separator-joined value ("a-b-c-NUMBER"): joining its groups would make one long wrong number.
        if (Regex.IsMatch(text, @"^\d[\d \-]*\d$") && !Regex.IsMatch(text, @"\d{7,}-|-\d{7,}") && !text.Contains('_')) Add(text);

        // 1b. flat value joined by "-" or "_": the part after the last separator is the number (exact digit count)
        if (_o.QrLastSegmentDigits > 0)
        {
            var parts = Regex.Split(text, @"[-_]");
            if (parts.Length >= 2)
            {
                var last = parts[^1].Trim();
                if (last.Length == _o.QrLastSegmentDigits && last.All(char.IsAsciiDigit)) Add(last);
            }
        }

        // 2a. JSON
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            try { using var doc = JsonDocument.Parse(text); WalkJson(doc.RootElement, Add); }
            catch (JsonException) { /* not JSON after all; other rules still apply */ }
        }

        // 2b. URL query, then key=value lists
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Query))
            foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                KeyValue(pair, Add);
        foreach (var part in Regex.Split(text, @"[;&|\r\n]+"))
            KeyValue(part, Add);

        return new Extraction(valid, invalid.Where(i => !valid.Contains(i)).ToList());
    }

    private void KeyValue(string pair, Action<string> add)
    {
        var eq = pair.IndexOf('=');
        if (eq <= 0) return;
        var key = Uri.UnescapeDataString(pair[..eq]).Trim();
        if (!_keys.Contains(key)) return;
        add(Uri.UnescapeDataString(pair[(eq + 1)..]));
    }

    private void WalkJson(JsonElement e, Action<string> add)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (_keys.Contains(p.Name) && p.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                        add(p.Value.ToString());
                    else
                        WalkJson(p.Value, add);
                }
                break;
            case JsonValueKind.Array:
                foreach (var i in e.EnumerateArray()) WalkJson(i, add);
                break;
        }
    }
}
