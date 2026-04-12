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
