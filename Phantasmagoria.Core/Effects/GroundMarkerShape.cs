using System.Text.RegularExpressions;

namespace Phantasmagoria.Core.Effects;

public enum MarkerOutline
{
    Circle,
    Donut,
    Cone,
    Line,
    Cross,
}

// The middle a marker leaves clear, in the same measure as its reach.
public readonly record struct MarkerHole(int Inner, int Outer);

// What a ground marker looks like, as far as its file name or the abilities drawn with it say.
public readonly partial record struct GroundMarkerShape(MarkerOutline Outline, int? AngleInDegrees = null, MarkerHole? Hole = null)
{
    private const int NarrowestCone = 10;
    private const int WidestCone = 359;
    private const double ShareThatAgrees = 0.9;

    public string Label
    {
        get
        {
            var outline = Outline == MarkerOutline.Cone && AngleInDegrees is { } angle ? $"Cone {angle}°" : Outline.ToString();
            return Hole is { } hole ? $"{outline} (hole {hole.Inner} of {hole.Outer})" : outline;
        }
    }

    public static GroundMarkerShape? FromFileName(string fileName)
    {
        var words = WordOrNumber().Matches(fileName.ToLowerInvariant()).Select(match => match.Value).ToArray();
        for (var at = 0; at < words.Length; at++)
        {
            var after = words.AsSpan(at + 1);
            switch (words[at])
            {
                case "circle" or "sircle" or "sicle" or "cir":
                    return Round(after, MarkerOutline.Circle);
                case "donut" or "don" or "dnt":
                    return Round(after, MarkerOutline.Donut);
                case "fan":
                    return Cone(after);
                case "laser" or "lazer" or "lz":
                    return new GroundMarkerShape(MarkerOutline.Line);
                case "cross":
                    return new GroundMarkerShape(MarkerOutline.Cross);
                case "general" when General(after) is { } outline:
                    return new GroundMarkerShape(outline);
            }
        }

        return null;
    }

    // The game's own shape numbers of the abilities drawn with a marker. A shape is told only when nearly all of them agree.
    public static GroundMarkerShape? FromCastTypes(IEnumerable<byte> castTypes)
    {
        var outlines = castTypes.Select(OutlineOfCastType).ToArray();
        var most = outlines
            .Where(outline => outline is not null)
            .GroupBy(outline => outline!.Value)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault();
        return most is not null && most.Count() >= outlines.Length * ShareThatAgrees ? new GroundMarkerShape(most.Key) : null;
    }

    // A file name and the abilities that disagree about the shape leave it untold.
    public static GroundMarkerShape? Agreed(GroundMarkerShape? fromFileName, GroundMarkerShape? fromUse)
    {
        if (fromFileName is not { } named)
        {
            return fromUse;
        }

        if (fromUse is not { } used || used.Outline == named.Outline)
        {
            return named;
        }

        return named is { Outline: MarkerOutline.Cone, Hole: not null } && used.Outline == MarkerOutline.Donut ? named : null;
    }

    private static MarkerOutline? OutlineOfCastType(byte castType) => castType switch
    {
        2 or 5 => MarkerOutline.Circle,
        3 or 13 => MarkerOutline.Cone,
        4 or 8 or 12 => MarkerOutline.Line,
        10 => MarkerOutline.Donut,
        11 => MarkerOutline.Cross,
        _ => null,
    };

    private static MarkerOutline? General(ReadOnlySpan<string> after) => after switch
    {
        ["1" or "01", ..] => MarkerOutline.Circle,
        ["02", ..] => MarkerOutline.Line,
        ["x", "02", ..] => MarkerOutline.Cross,
        _ => null,
    };

    private static GroundMarkerShape? Round(ReadOnlySpan<string> after, MarkerOutline outline)
    {
        if (!TryReadHole(after, out var hole))
        {
            return null;
        }

        return hole is null ? new GroundMarkerShape(outline) : new GroundMarkerShape(MarkerOutline.Donut, Hole: hole);
    }

    private static GroundMarkerShape? Cone(ReadOnlySpan<string> after)
    {
        int? angle = null;
        if (after is [var first, ..] && IsNumber(first) && after is not [_, "m", ..])
        {
            if (int.Parse(first) is >= NarrowestCone and <= WidestCone and var degrees)
            {
                angle = degrees;
            }
            else if (first.Length > 2 || int.Parse(first) >= NarrowestCone)
            {
                return null;
            }

            after = after[1..];
        }

        if (after is ["r", ..])
        {
            after = after[1..];
        }

        return TryReadHole(after, out var hole) ? new GroundMarkerShape(MarkerOutline.Cone, angle, hole) : null;
    }

    // Reads "2010" (reach 20, hole 10), "24 19" or "h30 m10". False when numbers are there and make no sense as a hole.
    private static bool TryReadHole(ReadOnlySpan<string> after, out MarkerHole? hole)
    {
        hole = null;
        if (after is ["o", var skipped, "h", ..] && IsNumber(skipped))
        {
            after = after[2..];
        }

        (int Outer, int Inner)? read = after switch
        {
            [{ Length: 4 } both, ..] when IsNumber(both) => (int.Parse(both[..2]), int.Parse(both[2..])),
            [{ Length: <= 2 } outer, { Length: <= 2 } inner, ..] when IsNumber(outer) && IsNumber(inner) => (int.Parse(outer), int.Parse(inner)),
            ["h", var outer, "m", var inner, ..] when IsNumber(outer) && IsNumber(inner) => (int.Parse(outer), int.Parse(inner)),
            _ => null,
        };
        if (read is not { } found || found.Inner == 0)
        {
            return true;
        }

        if (found.Inner >= found.Outer)
        {
            return false;
        }

        hole = new MarkerHole(found.Inner, found.Outer);
        return true;
    }

    private static bool IsNumber(string word) => word.Length is > 0 and <= 4 && word.All(char.IsAsciiDigit);

    [GeneratedRegex("[a-z]+|[0-9]+")]
    private static partial Regex WordOrNumber();
}
