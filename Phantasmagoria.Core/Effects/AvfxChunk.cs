using System.Buffers.Binary;
using System.Text;

namespace Phantasmagoria.Core.Effects;

// One block of an effect file: a name of up to four letters stored backwards, a length, then either a value or more
// blocks, padded to four bytes. Whatever was read is kept, padding and stray bytes included, so a file written back
// out is the file that was read.
public sealed class AvfxChunk
{
    public const int HeaderSize = 8;
    public const int DeepestNesting = 24;

    // Blocks whose bytes are text or packed records, however much they may look like more blocks.
    private static readonly HashSet<string> NeverNested = ["Name", "SdNm", "Path", "Keys", "Clip", "TLst", "VDrw", "VIdx", "VEmt", "VNum"];

    private AvfxChunk(uint tag, byte[]? payload, List<AvfxChunk>? children)
    {
        Tag = tag;
        this.payload = payload;
        Children = children;
    }

    public AvfxChunk(string name, byte[] payload)
        : this(TagOf(name), payload, null)
    {
    }

    public AvfxChunk(string name, IEnumerable<AvfxChunk> children)
        : this(TagOf(name), null, [.. children])
    {
    }

    public uint Tag { get; }

    public string Name => NameOf(Tag);

    public byte[]? Payload
    {
        get => payload;
        set => payload = IsContainer ? throw new InvalidOperationException("A block of blocks holds no value of its own.") : value ?? throw new ArgumentNullException(nameof(value));
    }

    public List<AvfxChunk>? Children { get; }

    public bool IsContainer => Children is not null;

    private byte[]? payload;

    // Padding as read, kept while the block is as long as it was. Otherwise, and for a block made here, zeros.
    private (byte[] Bytes, int ForLength)? padding;

    private byte[]? Padding => padding is { } read && read.ForLength == Length ? read.Bytes : null;

    public int? Int => Payload is { Length: 4 } bytes ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : null;

    public float? Float => Payload is { Length: 4 } bytes ? BinaryPrimitives.ReadSingleLittleEndian(bytes) : null;

    public string? Text => Payload is { } bytes ? Encoding.ASCII.GetString(bytes).TrimEnd('\0') : null;

    public static AvfxChunk Of(string name, int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return new AvfxChunk(name, bytes);
    }

    public static AvfxChunk Of(string name, float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return new AvfxChunk(name, bytes);
    }

    public static AvfxChunk Of(string name, bool value, int size = 4)
    {
        var bytes = new byte[size];
        bytes[0] = value ? (byte)1 : (byte)0;
        return new AvfxChunk(name, bytes);
    }

    public static AvfxChunk OfText(string name, string text) => new(name, [.. Encoding.ASCII.GetBytes(text), 0]);

    public static AvfxChunk Nest(string name, params AvfxChunk[] children) => new(name, children);

    public static uint TagOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length is 0 or > 4 || !name.All(char.IsAsciiLetterOrDigit))
        {
            throw new ArgumentException("A block's name is one to four letters or digits.", nameof(name));
        }

        uint tag = 0;
        for (var index = 0; index < name.Length; index++)
        {
            tag |= (uint)name[name.Length - 1 - index] << (8 * index);
        }

        return tag;
    }

    public static string NameOf(uint tag)
    {
        Span<char> letters = stackalloc char[4];
        var count = 0;
        for (var shift = 24; shift >= 0; shift -= 8)
        {
            if ((tag >> shift & 0xFF) is var letter and not 0)
            {
                letters[count++] = (char)letter;
            }
        }

        return new string(letters[..count]);
    }

    public AvfxChunk? Find(string name) => Children?.FirstOrDefault(child => child.Name == name);

    public IEnumerable<AvfxChunk> All(string name) => Children?.Where(child => child.Name == name) ?? [];

    // Every block below this one, depth first.
    public IEnumerable<AvfxChunk> Descendants()
    {
        foreach (var child in Children ?? [])
        {
            yield return child;
            foreach (var below in child.Descendants())
            {
                yield return below;
            }
        }
    }

    public int Length => Payload?.Length ?? Children!.Sum(child => child.WrittenLength);

    private int WrittenLength => HeaderSize + Length + (Padding?.Length ?? PaddingFor(Length));

    private static int PaddingFor(int length) => (4 - (length & 3)) & 3;

    // The first block of the file and any bytes after it. Nothing if the file does not begin with a whole block.
    public static AvfxChunk? Read(ReadOnlySpan<byte> file) => Read(file, out _);

    public static AvfxChunk? Read(ReadOnlySpan<byte> file, out byte[] after)
    {
        after = [];
        var cursor = 0;
        if (ReadOne(file, ref cursor, file.Length, 0) is not { } root)
        {
            return null;
        }

        after = file[cursor..].ToArray();
        return root;
    }

    public byte[] Write(ReadOnlySpan<byte> after = default)
    {
        var file = new byte[WrittenLength + after.Length];
        var cursor = WriteInto(file, 0);
        after.CopyTo(file.AsSpan(cursor));
        return file;
    }

    private int WriteInto(Span<byte> file, int cursor)
    {
        var length = Length;
        var kept = Padding;
        BinaryPrimitives.WriteUInt32LittleEndian(file[cursor..], Tag);
        BinaryPrimitives.WriteInt32LittleEndian(file[(cursor + 4)..], length);
        cursor += HeaderSize;
        if (Payload is { } payload)
        {
            payload.CopyTo(file[cursor..]);
            cursor += payload.Length;
        }
        else
        {
            foreach (var child in Children!)
            {
                cursor = child.WriteInto(file, cursor);
            }
        }

        if (kept is not null)
        {
            kept.CopyTo(file[cursor..]);
            return cursor + kept.Length;
        }

        file.Slice(cursor, PaddingFor(length)).Clear();
        return cursor + PaddingFor(length);
    }

    private static AvfxChunk? ReadOne(ReadOnlySpan<byte> file, ref int cursor, int limit, int depth)
    {
        if (limit - cursor < HeaderSize)
        {
            return null;
        }

        var tag = BinaryPrimitives.ReadUInt32LittleEndian(file[cursor..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(file[(cursor + 4)..]);
        var start = cursor + HeaderSize;
        if (!IsName(tag) || length > (uint)(limit - start))
        {
            return null;
        }

        var body = file.Slice(start, (int)length);
        var end = start + (int)length;
        var padded = Math.Min(PaddingFor((int)length), limit - end);
        var chunk = depth < DeepestNesting && !NeverNested.Contains(NameOf(tag)) && Nested(body, depth + 1) is { } children
            ? new AvfxChunk(tag, null, children)
            : new AvfxChunk(tag, body.ToArray(), null);
        chunk.padding = (file.Slice(end, padded).ToArray(), (int)length);
        cursor = end + padded;
        return chunk;
    }

    // The body read as blocks, if it is nothing but whole blocks.
    private static List<AvfxChunk>? Nested(ReadOnlySpan<byte> body, int depth)
    {
        if (body.Length < HeaderSize)
        {
            return null;
        }

        var children = new List<AvfxChunk>();
        var cursor = 0;
        while (cursor < body.Length)
        {
            if (ReadOne(body, ref cursor, body.Length, depth) is not { } child)
            {
                return null;
            }

            children.Add(child);
        }

        return children;
    }

    // Letters or digits, written backwards and so stored last first, with any unused places zero at the top.
    private static bool IsName(uint tag)
    {
        var ended = false;
        for (var shift = 0; shift < 32; shift += 8)
        {
            var letter = (char)(tag >> shift & 0xFF);
            if (letter == 0)
            {
                if (shift == 0)
                {
                    return false;
                }

                ended = true;
            }
            else if (ended || !char.IsAsciiLetterOrDigit(letter))
            {
                return false;
            }
        }

        return true;
    }
}
