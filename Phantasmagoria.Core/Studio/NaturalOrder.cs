namespace Phantasmagoria.Core.Studio;

// Names in the order a person would list them: letters without regard to case, and digits by the number they spell,
// so "Light 2" comes before "Light 10".
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();

    public int Compare(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return (left is null ? 0 : 1) - (right is null ? 0 : 1);
        }

        var (at, other) = (0, 0);
        while (at < left.Length && other < right.Length)
        {
            if (char.IsAsciiDigit(left[at]) && char.IsAsciiDigit(right[other]))
            {
                var number = DigitsFrom(left, ref at);
                var otherNumber = DigitsFrom(right, ref other);
                var byNumber = number.Length != otherNumber.Length ? number.Length - otherNumber.Length : number.SequenceCompareTo(otherNumber);
                if (byNumber != 0)
                {
                    return byNumber;
                }

                continue;
            }

            var byLetter = char.ToUpperInvariant(left[at]).CompareTo(char.ToUpperInvariant(right[other]));
            if (byLetter != 0)
            {
                return byLetter;
            }

            at++;
            other++;
        }

        var byLength = (left.Length - at) - (right.Length - other);
        return byLength != 0 ? byLength : string.CompareOrdinal(left, right);
    }

    // The run of digits without its leading zeroes, so the longer run is the larger number.
    private static ReadOnlySpan<char> DigitsFrom(string text, ref int at)
    {
        var start = at;
        while (at < text.Length && char.IsAsciiDigit(text[at]))
        {
            at++;
        }

        var digits = text.AsSpan(start, at - start).TrimStart('0');
        return digits.IsEmpty ? "0" : digits;
    }
}
