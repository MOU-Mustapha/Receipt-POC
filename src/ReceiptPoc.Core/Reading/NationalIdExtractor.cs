using System.Text.Json;
using System.Text.RegularExpressions;
using ReceiptPoc.Core.Config;

namespace ReceiptPoc.Core.Reading;

/// <summary>Candidates found in one piece of text. Valid = passed the validator; Invalid = a labelled/keyed value that did not.</summary>
/// <param name="Unreadable">Labelled lines with no readable value next to the label (e.g. OCR lost the digits). Evidence that
/// something is printed that we could not read, so any number found elsewhere is doubtful.</param>
public sealed record Extraction(IReadOnlyList<string> Valid, IReadOnlyList<string> Invalid, int Unreadable = 0)
{
    public static readonly Extraction Empty = new([], []);
}

/// <summary>
/// Finds candidate numbers. It never takes an unlabelled number:
/// from QR text only (1) the whole text, (2) the value of a configured key, (3) a value next to a configured label;
/// from printed text only a digit run on the same line as a configured label (or the line after a label-only line),
/// and never on a line that carries an excluded label.
/// </summary>
public sealed partial class NationalIdExtractor
{
    private readonly NationalIdOptions _o;
    private readonly NationalIdValidator _validator;
    private readonly string[] _labels, _excluded;
    private readonly HashSet<string> _keys;

    public NationalIdExtractor(NationalIdOptions o, NationalIdValidator validator)
    {
        _o = o;
        _validator = validator;
        _labels = o.Labels.Select(TextNormalizer.ForLabels).Where(l => l.Length > 0).ToArray();
        _excluded = o.ExcludedLabels.Select(TextNormalizer.ForLabels).Where(l => l.Length > 0).ToArray();
        _keys = new HashSet<string>(o.QrKeys.Select(k => k.Trim()), StringComparer.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"\d(?:[\d \u00A0\-]*\d)?")]
    private static partial Regex DigitRun();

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

        // 3. a labelled line inside the QR text
        var fromLabels = FromText(qrText);
        foreach (var v in fromLabels.Valid) if (!valid.Contains(v)) valid.Add(v);
        foreach (var v in fromLabels.Invalid) if (!invalid.Contains(v)) invalid.Add(v);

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

    public Extraction FromText(string text)
    {
        var lines = TextNormalizer.Digits(text).Split(['\r', '\n'], StringSplitOptions.None);
        var valid = new List<string>();
        var invalid = new List<string>();
        var unreadable = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var norm = TextNormalizer.ForLabels(lines[i]);
            if (norm.Length == 0) continue;
            if (HasLabel(norm, _excluded)) continue;
            if (!HasLabel(norm, _labels)) continue;

            var runs = Runs(lines[i]);
            // label alone on its line: the value is on the next line, if that line carries no label of its own
            if (runs.Count == 0 && i + 1 < lines.Length)
            {
                var next = TextNormalizer.ForLabels(lines[i + 1]);
                if (next.Length > 0 && !HasLabel(next, _excluded) && !HasLabel(next, _labels))
                    runs = Runs(lines[i + 1]);
            }

            if (runs.Count == 0) unreadable++;
            foreach (var d in runs)
            {
                if (_validator.IsValid(d)) { if (!valid.Contains(d)) valid.Add(d); }
                else if (!invalid.Contains(d)) invalid.Add(d);
            }
        }
        return new Extraction(valid, invalid.Where(x => !valid.Contains(x)).ToList(), unreadable);
    }

    /// <summary>
    /// The line carries one of the labels, allowing a few OCR character errors (e.g. «العقادي» for «العقاري»):
    /// up to 1 edit per 10 characters of the label, none for short labels.
    /// </summary>
    private static bool HasLabel(string normLine, string[] labels)
    {
        foreach (var label in labels)
        {
            if (normLine.Contains(label, StringComparison.Ordinal)) return true;
            var allowed = label.Length / 10;
            if (allowed > 0 && ApproxContains(normLine, label, allowed)) return true;
        }
        return false;
    }

    /// <summary>Sellers' algorithm: does <paramref name="pattern"/> occur in <paramref name="text"/> within <paramref name="maxEdits"/> edits?</summary>
    private static bool ApproxContains(string text, string pattern, int maxEdits)
    {
        var m = pattern.Length;
        var prev = new int[m + 1];
        var cur = new int[m + 1];
        for (var i = 0; i <= m; i++) prev[i] = i;
        foreach (var ch in text)
        {
            cur[0] = 0; // a match may start anywhere in the text
            for (var i = 1; i <= m; i++)
                cur[i] = Math.Min(Math.Min(prev[i] + 1, cur[i - 1] + 1), prev[i - 1] + (pattern[i - 1] == ch ? 0 : 1));
            if (cur[m] <= maxEdits) return true;
            (prev, cur) = (cur, prev);
        }
        return false;
    }

    private List<string> Runs(string line) =>
        DigitRun().Matches(line).Select(m => DigitsOnly(m.Value)).Where(d => d.Length >= _o.MinCandidateDigits).ToList();
}
