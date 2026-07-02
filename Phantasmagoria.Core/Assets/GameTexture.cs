using System.Buffers.Binary;

namespace Phantasmagoria.Core.Assets;

// The game's .tex format for an uncompressed picture: an 80-byte header, then each level of detail halved from the
// last, in blue, green, red, alpha order.
public static class GameTexture
{
    private const int HeaderLength = 80;
    private const uint Texture2D = 0x0080_0000;
    private const uint B8G8R8A8 = 0x1450;
    private const int MostLevels = 13;

    // Pixels are red, green, blue, alpha, row after row.
    public static byte[] FromRgba(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (width is < 1 or > 4096 || height is < 1 or > 4096 || rgba.Length != width * height * 4)
        {
            throw new ArgumentException("The pixels do not match the size given.");
        }

        var levels = new List<byte[]> { Swizzled(rgba) };
        var (levelWidth, levelHeight) = (width, height);
        while ((levelWidth > 1 || levelHeight > 1) && levels.Count < MostLevels)
        {
            var next = Halved(levels[^1], levelWidth, levelHeight);
            (levelWidth, levelHeight) = (Math.Max(1, levelWidth / 2), Math.Max(1, levelHeight / 2));
            levels.Add(next);
        }

        var file = new byte[HeaderLength + levels.Sum(level => level.Length)];
        var header = file.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(header, Texture2D);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], B8G8R8A8);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 1);
        header[14] = (byte)levels.Count;
        header[15] = 1;
        for (var lod = 0; lod < 3; lod++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[(16 + (lod * 4))..], (uint)Math.Min(lod, levels.Count - 1));
        }

        var at = HeaderLength;
        for (var level = 0; level < levels.Count; level++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[(28 + (level * 4))..], (uint)at);
            levels[level].CopyTo(file, at);
            at += levels[level].Length;
        }

        return file;
    }

    private static byte[] Swizzled(ReadOnlySpan<byte> rgba)
    {
        var bgra = rgba.ToArray();
        for (var at = 0; at < bgra.Length; at += 4)
        {
            (bgra[at], bgra[at + 2]) = (bgra[at + 2], bgra[at]);
        }

        return bgra;
    }

    // Each pixel of the next level is the average of the up to four beneath it.
    private static byte[] Halved(byte[] level, int width, int height)
    {
        var (nextWidth, nextHeight) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        var next = new byte[nextWidth * nextHeight * 4];
        for (var y = 0; y < nextHeight; y++)
        {
            for (var x = 0; x < nextWidth; x++)
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    var count = 0;
                    for (var dy = 0; dy < 2; dy++)
                    {
                        for (var dx = 0; dx < 2; dx++)
                        {
                            var (sx, sy) = ((x * 2) + dx, (y * 2) + dy);
                            if (sx < width && sy < height)
                            {
                                sum += level[(((sy * width) + sx) * 4) + channel];
                                count++;
                            }
                        }
                    }

                    next[(((y * nextWidth) + x) * 4) + channel] = (byte)((sum + (count / 2)) / count);
                }
            }
        }

        return next;
    }
}
