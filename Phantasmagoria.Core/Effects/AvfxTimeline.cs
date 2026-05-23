using System.Buffers.Binary;

namespace Phantasmagoria.Core.Effects;

public static class AvfxTimeline
{
    private const uint Unbound = 0xFFFFFFFF;
    private const int HeaderSize = 8;
    private const int LongestEndFrame = 10 * 60 * EffectLoop.TimelineFramesPerSecond;

    private static readonly uint Root = Tag("AVFX");
    private static readonly uint Timeline = Tag("TmLn");
    private static readonly uint Item = Tag("Item");
    private static readonly uint Binder = Tag("BdNo");
    private static readonly uint End = Tag("EdNo");

    public static uint Tag(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length != 4)
        {
            throw new ArgumentException("A tag is four characters.", nameof(name));
        }

        return (uint)name[0] << 24 | (uint)name[1] << 16 | (uint)name[2] << 8 | name[3];
    }

    public static int DetachFromCharacter(Span<byte> file)
    {
        var changed = 0;
        foreach (var (offset, length) in ItemFields(file, Binder))
        {
            if (length < sizeof(uint))
            {
                continue;
            }

            var value = file.Slice(offset, sizeof(uint));
            if (BinaryPrimitives.ReadUInt32LittleEndian(value) != Unbound)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(value, Unbound);
                changed++;
            }
        }

        return changed;
    }

    public static int? EndFrame(ReadOnlySpan<byte> file)
    {
        int? latest = null;
        foreach (var (offset, length) in ItemFields(file, End))
        {
            if (length < sizeof(int))
            {
                continue;
            }

            var frame = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(offset, sizeof(int)));
            if (frame is > 0 and <= LongestEndFrame && (latest is null || frame > latest))
            {
                latest = frame;
            }
        }

        return latest;
    }

    private static FieldWalk ItemFields(ReadOnlySpan<byte> file, uint field) => new(file, field);

    private readonly record struct Chunk(uint Tag, int Start, int Length);

    private static bool TryRead(ReadOnlySpan<byte> file, ref int cursor, int limit, out Chunk chunk)
    {
        chunk = default;
        if (cursor < 0 || limit - cursor < HeaderSize)
        {
            return false;
        }

        var tag = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(cursor, 4));
        var length = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(cursor + 4, 4));
        var start = cursor + HeaderSize;
        if (length > (uint)(limit - start))
        {
            return false;
        }

        chunk = new Chunk(tag, start, (int)length);
        var next = (long)start + (((long)length + 3) & ~3L);
        cursor = next > limit ? limit : (int)next;
        return true;
    }

    private ref struct FieldWalk
    {
        private readonly ReadOnlySpan<byte> file;
        private readonly uint field;
        private int rootCursor;
        private Chunk root;
        private int timelineCursor;
        private Chunk timeline;
        private int itemCursor;
        private Chunk item;
        private int fieldCursor;
        private int depth;

        public FieldWalk(ReadOnlySpan<byte> file, uint field)
        {
            this.file = file;
            this.field = field;
        }

        public (int Offset, int Length) Current { get; private set; }

        public readonly FieldWalk GetEnumerator() => this;

        public bool MoveNext()
        {
            while (true)
            {
                switch (depth)
                {
                    case 0:
                        if (!TryRead(file, ref rootCursor, file.Length, out root))
                        {
                            return false;
                        }

                        if (root.Tag == Root)
                        {
                            timelineCursor = root.Start;
                            depth = 1;
                        }

                        break;
                    case 1:
                        if (!TryRead(file, ref timelineCursor, root.Start + root.Length, out timeline))
                        {
                            depth = 0;
                        }
                        else if (timeline.Tag == Timeline)
                        {
                            itemCursor = timeline.Start;
                            depth = 2;
                        }

                        break;
                    case 2:
                        if (!TryRead(file, ref itemCursor, timeline.Start + timeline.Length, out item))
                        {
                            depth = 1;
                        }
                        else if (item.Tag == Item)
                        {
                            fieldCursor = item.Start;
                            depth = 3;
                        }

                        break;
                    default:
                        if (!TryRead(file, ref fieldCursor, item.Start + item.Length, out var found))
                        {
                            depth = 2;
                        }
                        else if (found.Tag == field)
                        {
                            Current = (found.Start, found.Length);
                            return true;
                        }

                        break;
                }
            }
        }
    }
}
