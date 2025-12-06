// Chunk walk ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio).

using System.Buffers.Binary;

namespace Phantasmagoria.Core.Effects;

public static class AvfxTimeline
{
    private const int ChunkHeaderSize = 8;
    private const uint NoBinding = 0xFFFFFFFF;

    private static readonly uint FileTag = Tag("AVFX");
    private static readonly uint TimelineTag = Tag("TmLn");
    private static readonly uint ItemTag = Tag("Item");
    private static readonly uint BinderTag = Tag("BdNo");

    public static int DetachFromCharacter(Span<byte> file)
    {
        var detached = 0;
        foreach (var root in ChunksIn(file, 0, file.Length))
        {
            if (root.Tag != FileTag)
            {
                continue;
            }

            foreach (var timeline in ChunksIn(file, root.PayloadStart, root.PayloadLength))
            {
                if (timeline.Tag == TimelineTag)
                {
                    detached += DetachItems(file, timeline);
                }
            }
        }

        return detached;
    }

    public static uint Tag(string name) =>
        (uint)((byte)name[0] << 24 | (byte)name[1] << 16 | (byte)name[2] << 8 | (byte)name[3]);

    private static int DetachItems(Span<byte> file, Chunk timeline)
    {
        var detached = 0;
        foreach (var item in ChunksIn(file, timeline.PayloadStart, timeline.PayloadLength))
        {
            if (item.Tag != ItemTag)
            {
                continue;
            }

            foreach (var field in ChunksIn(file, item.PayloadStart, item.PayloadLength))
            {
                if (field.Tag == BinderTag && field.PayloadLength >= sizeof(uint))
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(file[field.PayloadStart..], NoBinding);
                    detached++;
                    break;
                }
            }
        }

        return detached;
    }

    private static List<Chunk> ChunksIn(ReadOnlySpan<byte> file, int start, int length)
    {
        var chunks = new List<Chunk>();
        var end = Math.Min((long)start + length, file.Length);
        long cursor = start;

        while (cursor + ChunkHeaderSize <= end)
        {
            var tag = BinaryPrimitives.ReadUInt32LittleEndian(file[(int)cursor..]);
            var payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(file[(int)(cursor + 4)..]);
            var payloadStart = cursor + ChunkHeaderSize;
            if (payloadStart + payloadLength > end)
            {
                break;
            }

            chunks.Add(new Chunk(tag, (int)payloadStart, (int)payloadLength));
            cursor = payloadStart + ((payloadLength + 3L) & ~3L);
        }

        return chunks;
    }

    private readonly record struct Chunk(uint Tag, int PayloadStart, int PayloadLength);
}
