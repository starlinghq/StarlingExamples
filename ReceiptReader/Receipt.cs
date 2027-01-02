using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

internal sealed record Line([property: JsonRequired] string Text, [property: JsonRequired] float Confidence,
    [property: JsonRequired] float DetectionScore);

internal sealed record Field(string? Value, int? Line, int? Start, int? End, string? Reason)
{
    public static Field Unresolved(string reason, int? line = null) => new(null, line, null, null, reason);
}

// This grammar describes the bundled fictional slips. Never guess a price from a sum or repair OCR digits.
internal sealed record Receipt(Field Shop, Field Date, Field[] Items, Field Total)
{
    private const float MinimumConfidence = 0.90f;
    private static readonly string[] Labels = ["SHOP:", "DATE:", "ITEM:", "TOTAL:"];

    public static Receipt Parse(Line[] lines)
    {
        foreach (var line in lines)
            if (line?.Text is null || !float.IsFinite(line.Confidence) || !float.IsFinite(line.DetectionScore)
                || line.Confidence is < 0 or > 1 || line.DetectionScore is < 0 or > 1)
                throw new InvalidDataException("Each line requires text and scores between zero and one.");

        int[] Find(string label) => [.. Enumerable.Range(0, lines.Length)
            .Where(i => lines[i].Text.StartsWith(label, StringComparison.Ordinal))];

        Field Read(int i, string label, Func<string, bool> valid)
        {
            Line line = lines[i];
            if (line.Confidence < MinimumConfidence)
                return Field.Unresolved("low recognition confidence", i);
            string value = line.Text[label.Length..].Trim();
            if (value.Length == 0 || !valid(value))
                return Field.Unresolved("invalid format", i);
            if (i + 1 < lines.Length && !Labels.Any(l => lines[i + 1].Text.StartsWith(l, StringComparison.Ordinal)))
                return Field.Unresolved("possible continuation on next line", i);

            int start = line.Text.IndexOf(value, label.Length, StringComparison.Ordinal);
            return new Field(value, i, start, start + value.Length, null);
        }

        Field Single(string label, Func<string, bool> valid) => Find(label) switch
        {
            [] => Field.Unresolved("label absent"),
            [int i] => Read(i, label, valid),
            _ => Field.Unresolved("duplicate label"),
        };

        var items = Find("ITEM:").Select(i => Read(i, "ITEM:", s =>
            Regex.IsMatch(s, @"^[A-Z]+(?: [A-Z]+)* [0-9]+\.[0-9]{2}\z", RegexOptions.NonBacktracking))).ToArray();
        return new Receipt(
            Single("SHOP:", s => Regex.IsMatch(s, @"^[A-Z]+(?: [A-Z]+)*\z", RegexOptions.NonBacktracking)),
            Single("DATE:", s => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)),
            items.Length == 0 ? [Field.Unresolved("label absent")] : items,
            Single("TOTAL:", s => Regex.IsMatch(s, @"^[0-9]+\.[0-9]{2}\z", RegexOptions.NonBacktracking)));
    }
}
