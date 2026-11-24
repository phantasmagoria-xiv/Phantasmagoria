using System.Buffers.Binary;

namespace Phantasmagoria.Core.Effects;

// A copy of a game texture keeping only the brightness of its colours (the largest of red, green and blue), in the same
// format and size, for an effect to colour afresh (EffectRecolour). A block-compressed texture is greyed at each block's
// two end colours, which the block's other colours lie between, so no block is decoded or packed again.
public static class GreyedTexture
{
    public const int LargestTexture = 8 << 20;

    private const int HeaderLength = 80;
    private const uint Dxt1 = 0x3420;
    private const uint Dxt3 = 0x3430;
    private const uint Dxt5 = 0x3431;
    private const uint B8G8R8A8 = 0x1450;
    private const uint B8G8R8X8 = 0x1451;
    private const uint AllIndicesSwapped = 0x5555_5555;

    // Parts of a colour this close, out of 255, already count as grey.
    private const int NearlyGrey = 20;

    // Nothing for a texture already grey, one only alpha or brightness to begin with, a format not handled here (BC7
    // among them), or one that is not a whole texture.
    public static byte[]? Of(ReadOnlySpan<byte> texture)
    {
        if (texture.Length is < HeaderLength or > LargestTexture
            || BinaryPrimitives.ReadUInt32LittleEndian(texture[28..]) is not (>= HeaderLength and var start) || start >= texture.Length)
        {
            return null;
        }

        var (stride, colourAt) = BinaryPrimitives.ReadUInt32LittleEndian(texture[4..]) switch
        {
            Dxt1 => (8, 0),
            Dxt3 or Dxt5 => (16, 8),
            B8G8R8A8 or B8G8R8X8 => (4, -1),
            _ => (0, 0),
        };

        if (stride == 0 || (texture.Length - (int)start) % stride != 0)
        {
            return null;
        }

        var greyed = texture.ToArray();
        var changed = false;
        for (var at = (int)start; at < greyed.Length; at += stride)
        {
            var block = greyed.AsSpan(at, stride);
            changed |= colourAt < 0 ? GreyPixel(block) : GreyBlock(block[colourAt..], threeColoursAllowed: stride == 8);
        }

        return changed ? greyed : null;
    }

    private static bool GreyPixel(Span<byte> bgra)
    {
        var brightness = Math.Max(bgra[0], Math.Max(bgra[1], bgra[2]));
        if (brightness - Math.Min(bgra[0], Math.Min(bgra[1], bgra[2])) <= NearlyGrey)
        {
            return false;
        }

        bgra[0] = bgra[1] = bgra[2] = brightness;
        return true;
    }

    // Two end colours of five, six and five bits, then two bits a pixel choosing between them. In DXT1 the order of the
    // ends matters: the first above the second gives four colours, otherwise three and a transparent one, so greyed
    // ends that change places are swapped back and the choices with them.
    private static bool GreyBlock(Span<byte> block, bool threeColoursAllowed)
    {
        var (first, second) = (BinaryPrimitives.ReadUInt16LittleEndian(block), BinaryPrimitives.ReadUInt16LittleEndian(block[2..]));
        var (greyFirst, greySecond) = (Grey(first), Grey(second));
        if (greyFirst == first && greySecond == second)
        {
            return false;
        }

        var indices = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
        if (threeColoursAllowed && first > second && greyFirst == greySecond)
        {
            // Four equal colours would read as three and a transparent one. Every pixel takes the first instead.
            indices = 0;
        }
        else if (threeColoursAllowed && (first > second) != (greyFirst > greySecond) && greyFirst != greySecond)
        {
            (greyFirst, greySecond) = (greySecond, greyFirst);
            indices ^= first > second ? AllIndicesSwapped : ~(indices >> 1) & AllIndicesSwapped;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(block, greyFirst);
        BinaryPrimitives.WriteUInt16LittleEndian(block[2..], greySecond);
        BinaryPrimitives.WriteUInt32LittleEndian(block[4..], indices);
        return true;
    }

    // A colour already all but grey is kept as it is, so a grey texture needs no copy.
    private static ushort Grey(ushort colour)
    {
        var (red, green, blue) = ((colour >> 11) / 31f, ((colour >> 5) & 0x3F) / 63f, (colour & 0x1F) / 31f);
        var brightness = MathF.Max(red, MathF.Max(green, blue));
        if (brightness - MathF.Min(red, MathF.Min(green, blue)) <= NearlyGrey / 255f)
        {
            return colour;
        }

        var five = (int)MathF.Round(brightness * 31f);
        return (ushort)((five << 11) | ((int)MathF.Round(five * 63f / 31f) << 5) | five);
    }
}
