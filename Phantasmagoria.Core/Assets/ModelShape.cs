using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Phantasmagoria.Core.Assets;

// A group's own model as Lantern hands it on: one mesh, shared texture coordinates and triangles, and up to a few
// frames of positions and normals played in turn. Lantern builds it from what the host uploaded. It is read again here
// and refused whole if anything is out of bounds, so only what fits the game's model file reaches it.
public sealed record ModelShape(Vector2[] Uvs, ushort[] Indices, ModelFrame[] Frames, int[] DelaysMs)
{
    public const string Magic = "PHMODEL1";
    public const int MostVertices = 65535;
    public const int MostTriangles = 20000;
    public const int MostFrames = 8;
    public const int ShortestDelayMs = 50;
    public const int LongestDelayMs = 10000;
    public const float FarthestReach = 64f;

    public int VertexCount => Uvs.Length;

    public int LengthMs => DelaysMs.Sum();

    public int FrameAt(double seconds)
    {
        if (Frames.Length == 1)
        {
            return 0;
        }

        var into = (long)Math.Floor(seconds * 1000d) % LengthMs;
        into = into < 0 ? into + LengthMs : into;
        for (var frame = 0; frame < Frames.Length; frame++)
        {
            into -= DelaysMs[frame];
            if (into < 0)
            {
                return frame;
            }
        }

        return 0;
    }

    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var position in Frames.SelectMany(frame => frame.Positions))
        {
            (min, max) = (Vector3.Min(min, position), Vector3.Max(max, position));
        }

        return (min, max);
    }

    // How much room it takes at full size, across, deep and tall, in yalms.
    public string DescribeSize()
    {
        var (min, max) = Bounds();
        var size = max - min;
        return $"{size.X:0.0} × {size.Z:0.0} yalms, {size.Y:0.0} tall";
    }

    public static ModelShape? Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return Parse(bytes);
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static ModelShape? Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 || !bytes[..8].SequenceEqual(Encoding.ASCII.GetBytes(Magic)))
        {
            return null;
        }

        var (vertices, indexCount, frames) = (U32(bytes, 8), U32(bytes, 12), U32(bytes, 16));
        if (vertices is < 3 or > MostVertices || indexCount % 3 != 0 || indexCount is < 3 or > MostTriangles * 3 || frames is < 1 or > MostFrames)
        {
            return null;
        }

        var at = 20;
        var delays = new int[frames];
        for (var frame = 0; frame < frames; frame++, at += 4)
        {
            delays[frame] = (int)U32(bytes, at);
            if (frames > 1 && delays[frame] is < ShortestDelayMs or > LongestDelayMs)
            {
                return null;
            }
        }

        var indexBytes = (indexCount * 2 + 3) / 4 * 4;
        if (bytes.Length != at + (vertices * 8) + indexBytes + (frames * vertices * 24))
        {
            return null;
        }

        var uvs = new Vector2[vertices];
        for (var vertex = 0; vertex < vertices; vertex++, at += 8)
        {
            uvs[vertex] = new Vector2(F32(bytes, at), F32(bytes, at + 4));
            if (!float.IsFinite(uvs[vertex].X) || !float.IsFinite(uvs[vertex].Y) || MathF.Abs(uvs[vertex].X) > 1000 || MathF.Abs(uvs[vertex].Y) > 1000)
            {
                return null;
            }
        }

        var indices = new ushort[indexCount];
        for (var index = 0; index < indexCount; index++)
        {
            indices[index] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + (index * 2))..]);
            if (indices[index] >= vertices)
            {
                return null;
            }
        }

        at += indexBytes;
        var read = new ModelFrame[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            var positions = Vectors(bytes, ref at, vertices);
            var normals = Vectors(bytes, ref at, vertices);
            if (positions.Any(position => !IsFinite(position) || MathF.Abs(position.X) > FarthestReach || MathF.Abs(position.Y) > FarthestReach || MathF.Abs(position.Z) > FarthestReach)
                || normals.Any(normal => !IsFinite(normal) || normal.LengthSquared() > 4f))
            {
                return null;
            }

            read[frame] = new ModelFrame(positions, normals);
        }

        return new ModelShape(uvs, indices, read, delays);
    }

    public byte[] ToBytes()
    {
        var indexBytes = (Indices.Length * 2 + 3) / 4 * 4;
        var bytes = new byte[20 + (Frames.Length * 4) + (VertexCount * 8) + indexBytes + (Frames.Length * VertexCount * 24)];
        Encoding.ASCII.GetBytes(Magic).CopyTo(bytes, 0);
        var at = 8;
        foreach (var value in new[] { VertexCount, Indices.Length, Frames.Length }.Concat(DelaysMs))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), (uint)value);
            at += 4;
        }

        foreach (var uv in Uvs)
        {
            Write(bytes, ref at, uv.X, uv.Y);
        }

        for (var index = 0; index < Indices.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + (index * 2)), Indices[index]);
        }

        at += indexBytes;
        foreach (var frame in Frames)
        {
            foreach (var vector in frame.Positions.Concat(frame.Normals))
            {
                Write(bytes, ref at, vector.X, vector.Y, vector.Z);
            }
        }

        return bytes;
    }

    private static Vector3[] Vectors(ReadOnlySpan<byte> bytes, ref int at, int count)
    {
        var vectors = new Vector3[count];
        for (var vertex = 0; vertex < count; vertex++, at += 12)
        {
            vectors[vertex] = new Vector3(F32(bytes, at), F32(bytes, at + 4), F32(bytes, at + 8));
        }

        return vectors;
    }

    private static void Write(byte[] bytes, ref int at, params float[] values)
    {
        foreach (var value in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at), value);
            at += 4;
        }
    }

    private static bool IsFinite(Vector3 vector) => float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private static int U32(ReadOnlySpan<byte> bytes, int at) => (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]), int.MaxValue);

    private static float F32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadSingleLittleEndian(bytes[at..]);
}

public sealed record ModelFrame(Vector3[] Positions, Vector3[] Normals);
