using System.Text;

namespace Phantasmagoria.Core.Scenes;

// A host's own name for one item, and the reminder they may leave on it. Both are tidied to what Lantern accepts.
public static class ItemName
{
    public const int Longest = 48;

    public static string? Clean(string? name) => Plain(name, Longest, keepsLineBreaks: false);

    internal static string? Plain(string? text, int longest, bool keepsLineBreaks)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var plain = new StringBuilder(Math.Min(text.Length, longest));
        foreach (var letter in text.Trim().EnumerateRunes())
        {
            var isKept = letter != Rune.ReplacementChar && (!Rune.IsControl(letter) || (keepsLineBreaks && letter.Value == '\n'));
            if (isKept && plain.Length + letter.Utf16SequenceLength <= longest)
            {
                plain.Append(letter.ToString());
            }
        }

        var cleaned = plain.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}

public static class ItemNote
{
    public const int Longest = 200;

    public static string? Clean(string? note) => ItemName.Plain(note, Longest, keepsLineBreaks: true);
}
