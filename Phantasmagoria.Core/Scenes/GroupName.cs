using System.Text;

namespace Phantasmagoria.Core.Scenes;

public static class GroupName
{
    public const int Longest = 32;

    public static string? Clean(string? name)
    {
        var trimmed = name?.Trim();
        return trimmed is { Length: > 0 and <= Longest } && trimmed.EnumerateRunes().All(IsPrintable) ? trimmed : null;
    }

    public static string NotAmong(IReadOnlySet<string> taken, string wanted, int longest = Longest)
    {
        if (!taken.Contains(wanted))
        {
            return wanted;
        }

        for (var number = 2; ; number++)
        {
            var suffix = $" {number}";
            var candidate = Shortened(wanted, longest - suffix.Length) + suffix;
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static string Shortened(string name, int length)
    {
        if (name.Length <= length)
        {
            return name;
        }

        var cut = char.IsHighSurrogate(name[length - 1]) ? length - 1 : length;
        return name[..cut].TrimEnd();
    }

    // A lone surrogate reads as the replacement character, and cannot travel as text.
    private static bool IsPrintable(Rune letter) => !Rune.IsControl(letter) && letter != Rune.ReplacementChar;
}
