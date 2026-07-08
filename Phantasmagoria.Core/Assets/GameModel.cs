using System.Buffers.Binary;
using System.Numerics;

namespace Phantasmagoria.Core.Assets;

// A game model file of our own geometry, written over the game's simplest background model: one level of detail, one
// mesh and one material, positions in one stream and normals with texture coordinates in a second. Only the counts,
// sizes and bounds change. Every other byte of the template is kept, so the file is laid out as the game's own.
public static class GameModel
{
    private const int VertexData = 684;
    private const int PositionStride = 8;
    private const int NormalStride = 12;

    private const int IndexOffset = 28;
    private const int VertexBufferSize = 40;
    private const int IndexBufferSize = 52;
    private const int Radius = 268;
    private const int LodEdgeOffset = 356;
    private const int LodVertexBufferSize = 368;
    private const int LodIndexBufferSize = 372;
    private const int LodIndexOffset = 380;
    private const int MeshVertexCount = 504;
    private const int MeshIndexCount = 508;
    private const int MeshSecondStream = 528;
    private const int Bounds = 556;

    // The template is the game's own. It is checked to be the layout written over before anything is changed.
    public static bool Fits(ReadOnlySpan<byte> template) =>
        template.Length > VertexData
        && U32(template, 16) == VertexData
        && U16(template, 12) == 1
        && U16(template, 14) == 1
        && template[64] == 1
        && template[539] == 2
        && template[536] == PositionStride
        && template[537] == NormalStride;

    public static byte[] Written(ReadOnlySpan<byte> template, ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals, ReadOnlySpan<Vector2> uvs, ReadOnlySpan<ushort> indices)
    {
        if (!Fits(template))
        {
            throw new ArgumentException("The template is not the model this writes over.");
        }

        if (positions.Length is 0 or > ModelShape.MostVertices || normals.Length != positions.Length || uvs.Length != positions.Length || indices.Length % 3 != 0)
        {
            throw new ArgumentException("The geometry does not add up.");
        }

        var vertexBytes = positions.Length * (PositionStride + NormalStride);
        var indexBytes = indices.Length * 2;
        var file = new byte[VertexData + vertexBytes + indexBytes];
        template[..VertexData].CopyTo(file);

        var at = VertexData;
        foreach (var position in positions)
        {
            at = Halves(file, at, position.X, position.Y, position.Z, 1f);
        }

        for (var vertex = 0; vertex < positions.Length; vertex++)
        {
            var normal = normals[vertex].LengthSquared() > 0 ? Vector3.Normalize(normals[vertex]) : Vector3.UnitY;
            at = Halves(file, at, normal.X, normal.Y, normal.Z, 0f, uvs[vertex].X, uvs[vertex].Y);
        }

        foreach (var index in indices)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), index);
            at += 2;
        }

        var indexOffset = (uint)(VertexData + vertexBytes);
        Put(file, IndexOffset, indexOffset);
        Put(file, VertexBufferSize, (uint)vertexBytes);
        Put(file, IndexBufferSize, (uint)indexBytes);
        Put(file, LodEdgeOffset, indexOffset);
        Put(file, LodVertexBufferSize, (uint)vertexBytes);
        Put(file, LodIndexBufferSize, (uint)indexBytes);
        Put(file, LodIndexOffset, indexOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(MeshVertexCount), (ushort)positions.Length);
        Put(file, MeshIndexCount, (uint)indices.Length);
        Put(file, MeshSecondStream, (uint)(positions.Length * PositionStride));

        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var position in positions)
        {
            (min, max) = (Vector3.Min(min, position), Vector3.Max(max, position));
        }

        BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(Radius), Vector3.Distance(min, max) / 2);
        for (var box = 0; box < 2; box++)
        {
            var corner = Bounds + (box * 32);
            Floats(file, corner, min.X, min.Y, min.Z, 1f, max.X, max.Y, max.Z, 1f);
        }

        return file;
    }

    private static int Halves(byte[] file, int at, params float[] values)
    {
        foreach (var value in values)
        {
            BinaryPrimitives.WriteHalfLittleEndian(file.AsSpan(at), (Half)value);
            at += 2;
        }

        return at;
    }

    private static void Floats(byte[] file, int at, params float[] values)
    {
        foreach (var value in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(at), value);
            at += 4;
        }
    }

    private static void Put(byte[] file, int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), value);

    private static uint U32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);

    private static ushort U16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
}
