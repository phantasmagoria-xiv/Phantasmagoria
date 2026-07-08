using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Phantasmagoria.Core.Scenes;

// A moving picture holds its frames in a grid, left to right and top to bottom, and says so in a text chunk Lantern
// writes after the PNG header, so the layout is covered by the digest like the pixels are.
public sealed record PictureSheet(int Frames, int Columns, IReadOnlyList<int> DelaysMs)
{
    public const string Keyword = "Phantasmagoria";
    private const int MostFrames = 48;
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public int Rows => (Frames + Columns - 1) / Columns;

    public int LengthMs => DelaysMs.Sum();

    // Every guest counts from the same clock, so a moving picture plays in step for all of them.
    public int FrameAt(double seconds)
    {
        var into = (long)Math.Floor(seconds * 1000d) % LengthMs;
        if (into < 0)
        {
            into += LengthMs;
        }

        for (var frame = 0; frame < Frames; frame++)
        {
            into -= DelaysMs[frame];
            if (into < 0)
            {
                return frame;
            }
        }

        return Frames - 1;
    }

    // Without leave to flash, a moving picture changes at most three times a second, the most that is safe to see.
    public const double SafeChangesPerSecond = 3;

    public int FrameAt(double seconds, bool mayFlash) =>
        FrameAt(mayFlash ? seconds : Math.Floor(seconds * SafeChangesPerSecond) / SafeChangesPerSecond);

    // The frame's corners in the sheet, as fractions of its width and height.
    public (float U0, float V0, float U1, float V1) Corners(int frame)
    {
        var column = frame % Columns;
        var row = frame / Columns;
        return ((float)column / Columns, (float)row / Rows, (float)(column + 1) / Columns, (float)(row + 1) / Rows);
    }

    public static PictureSheet? Read(ReadOnlySpan<byte> png)
    {
        if (!png.StartsWith(Signature))
        {
            return null;
        }

        var at = Signature.Length;
        while (at + 12 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png[at..]);
            var type = png.Slice(at + 4, 4);
            if (length < 0 || at + 12 + length > png.Length || type.SequenceEqual("IDAT"u8))
            {
                return null;
            }

            if (type.SequenceEqual("tEXt"u8))
            {
                var data = png.Slice(at + 8, length);
                var split = data.IndexOf((byte)0);
                if (split > 0 && Encoding.Latin1.GetString(data[..split]) == Keyword)
                {
                    return Parse(Encoding.Latin1.GetString(data[(split + 1)..]));
                }
            }

            at += 12 + length;
        }

        return null;
    }

    public static PictureSheet? Parse(string text)
    {
        var fields = text.Split(';').Select(field => field.Split('=', 2)).Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1]);
        if (!fields.TryGetValue("frames", out var framesText) || !int.TryParse(framesText, CultureInfo.InvariantCulture, out var frames)
            || !fields.TryGetValue("columns", out var columnsText) || !int.TryParse(columnsText, CultureInfo.InvariantCulture, out var columns)
            || !fields.TryGetValue("delays", out var delaysText))
        {
            return null;
        }

        var delays = new List<int>();
        foreach (var each in delaysText.Split(','))
        {
            if (!int.TryParse(each, CultureInfo.InvariantCulture, out var delay) || delay <= 0)
            {
                return null;
            }

            delays.Add(delay);
        }

        return frames is >= 2 and <= MostFrames && columns is >= 1 && columns <= frames && delays.Count == frames ? new PictureSheet(frames, columns, delays) : null;
    }
}
