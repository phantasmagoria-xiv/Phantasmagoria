using System.Buffers.Binary;
using System.Numerics;

namespace Phantasmagoria.Core.Assets;

// A game material's shader constants, so a copy can carry a colour of our own.
public static class GameMaterial
{
    public const uint DiffuseColour = 0x2C2A34DD;
    public const uint EmissiveColour = 0x38A64362;

    public static byte[] WithConstant(ReadOnlySpan<byte> material, uint constant, ReadOnlySpan<float> values)
    {
        var copy = material.ToArray();
        var (at, size) = PlaceOf(copy, constant) ?? throw new ArgumentException($"The material has no constant {constant:x8}.");
        if (size != values.Length * 4)
        {
            throw new ArgumentException("The constant is not that size.");
        }

        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(copy.AsSpan(at + (index * 4)), values[index]);
        }

        return copy;
    }

    public static byte[] Tinted(ReadOnlySpan<byte> material, Vector3 colour) =>
        WithConstant(material, DiffuseColour, [colour.X, colour.Y, colour.Z]);

    // Where the constant's values lie in the file, read as the game lays the material out.
    private static (int At, int Size)? PlaceOf(ReadOnlySpan<byte> material, uint constant)
    {
        var stringTable = U16(material, 8);
        var (textures, uvSets, colourSets, additional) = (material[12], material[13], material[14], material[15]);
        var at = 16 + (4 * (textures + uvSets + colourSets)) + stringTable + additional + U16(material, 6);
        var (valueBytes, keys, constants, samplers) = (U16(material, at), U16(material, at + 2), U16(material, at + 4), U16(material, at + 6));
        at += 12 + (8 * keys);
        var values = at + (8 * constants) + (12 * samplers);
        for (var index = 0; index < constants; index++, at += 8)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(material[at..]) == constant)
            {
                var (offset, size) = (U16(material, at + 4), U16(material, at + 6));
                return offset + size <= valueBytes && values + offset + size <= material.Length ? (values + offset, size) : null;
            }
        }

        return null;
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
}
