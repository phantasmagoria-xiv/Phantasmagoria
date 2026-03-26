namespace Phantasmagoria.Core.Studio;

// Pads laid in rows across a width: as many columns as fit at the smallest pad, each then widened to share the row,
// up to the largest a pad may be.
public readonly record struct PadGrid(int Columns, int Rows, float PadWidth)
{
    public static PadGrid For(int pads, float width, float smallestPad, float largestPad, float gap)
    {
        if (pads <= 0)
        {
            return new PadGrid(0, 0, 0f);
        }

        var fitting = float.IsFinite(width) ? (int)MathF.Floor((width + gap) / (smallestPad + gap)) : 1;
        var columns = Math.Clamp(fitting, 1, pads);
        var shared = (width - gap * (columns - 1)) / columns;
        return new PadGrid(columns, (pads + columns - 1) / columns, Math.Clamp(shared, Math.Min(smallestPad, Math.Max(width, 1f)), largestPad));
    }

    public (int Column, int Row) CellOf(int pad) => Columns <= 0 ? (0, 0) : (pad % Columns, pad / Columns);
}

// The number keys fire the first pads: 1 to 9, then 0 for the tenth. Keys are Windows virtual-key codes.
public static class PadKeys
{
    public const int AltKey = 0x12;

    public static readonly IReadOnlyList<(int Key, string Name)> All =
        [.. Enumerable.Range(1, 9).Select(digit => (0x30 + digit, digit.ToString())), (0x30, "0")];

    public static string? NameFor(int pad) => pad >= 0 && pad < All.Count ? All[pad].Name : null;
}

// Turns number keys held into pads pressed once each. A key already down when listening starts gives nothing until
// pressed again, and a key held with Ctrl, Shift or Alt is someone else's shortcut.
public sealed class PadKeyListener
{
    private readonly HashSet<int> held = [];

    public IReadOnlyList<int> Heard(Func<int, bool> isDown, bool listening)
    {
        var modified = isDown(Shortcuts.ControlKey) || isDown(Shortcuts.ShiftKey) || isDown(PadKeys.AltKey);
        List<int>? heard = null;
        for (var pad = 0; pad < PadKeys.All.Count; pad++)
        {
            var key = PadKeys.All[pad].Key;
            if (!isDown(key))
            {
                held.Remove(key);
            }
            else if (held.Add(key) && listening && !modified)
            {
                (heard ??= []).Add(pad);
            }
        }

        return heard ?? (IReadOnlyList<int>)[];
    }
}
