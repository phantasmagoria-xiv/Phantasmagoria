namespace Phantasmagoria.Core.Lantern;

public sealed record ReportCategory(string OnTheWire, string Label);

// What a guest can report a venue for, in the words Lantern knows them by.
public static class VenueReports
{
    public const int MostRemarkLength = 500;

    public static readonly IReadOnlyList<ReportCategory> Categories =
    [
        new("harassment", "Harassment"),
        new("hateful", "Hateful content"),
        new("adult_content", "Adult content shown without warning"),
        new("flashing", "Dangerous flashing"),
        new("impersonation", "Pretending to be another venue or person"),
        new("other", "Something else"),
    ];

    public static string? Remarks(string typed)
    {
        var said = typed.Trim();
        return said.Length == 0 ? null : said[..Math.Min(said.Length, MostRemarkLength)];
    }

    // Lantern's refusals are written as the rest of a sentence. Shown alone they begin one.
    public static string Reason(string refusal)
    {
        if (refusal.Length == 0)
        {
            return "Lantern would not take the report.";
        }

        var sentence = $"{char.ToUpperInvariant(refusal[0])}{refusal[1..]}";
        return sentence[^1] is '.' or '!' or '?' ? sentence : $"{sentence}.";
    }
}
