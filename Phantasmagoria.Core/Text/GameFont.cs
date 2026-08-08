using System.Buffers.Binary;
using System.Text;

namespace Phantasmagoria.Core.Text;

// One of the game's own fonts: a descriptor of where each letter lies in a set of shared atlases, four letters deep,
// one in each colour channel of a sixteen-bit texture. Coverage is four bits a pixel.
public sealed class GameFont
{
    public sealed record Glyph(int Page, int Channel, int X, int Y, int Width, int Height, int Advance, int Top);

    private const int GlyphEntry = 16;
    private const int KerningEntry = 16;
    private const int AtlasHeader = 80;
    private const int AtlasFormat = 0x1440;

    // The atlas channels in descriptor order, as bit shifts into each sixteen-bit pixel.
    private static readonly int[] ChannelShifts = [8, 4, 0, 12];

    private readonly Dictionary<int, Glyph> glyphs;
    private readonly Dictionary<(int, int), int> kerning;
    private readonly Func<int, ushort[]?> pages;
    private readonly int atlasWidth;

    private GameFont(float size, int lineHeight, int ascent, int atlasWidth, Dictionary<int, Glyph> glyphs, Dictionary<(int, int), int> kerning, Func<int, ushort[]?> pages)
    {
        (Size, LineHeight, Ascent, this.atlasWidth, this.glyphs, this.kerning, this.pages) = (size, lineHeight, ascent, atlasWidth, glyphs, kerning, pages);
    }

    public float Size { get; }

    public int LineHeight { get; }

    public int Ascent { get; }

    // Pages are numbered from nought, as font1.tex is the first.
    public static GameFont? Read(byte[] descriptor, Func<int, ushort[]?> pages)
    {
        if (descriptor.Length < 64 || Encoding.ASCII.GetString(descriptor, 0, 4) != "fcsv")
        {
            return null;
        }

        var table = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(8));
        var kerningTable = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(12));
        if (table + 32 > descriptor.Length)
        {
            return null;
        }

        var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(table + 4));
        var width = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(table + 16));
        var size = BinaryPrimitives.ReadSingleLittleEndian(descriptor.AsSpan(table + 20));
        var lineHeight = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(table + 24));
        var ascent = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(table + 28));
        var glyphs = new Dictionary<int, Glyph>(count);
        for (var index = 0; index < count && table + 32 + ((index + 1) * GlyphEntry) <= descriptor.Length; index++)
        {
            var entry = descriptor.AsSpan(table + 32 + (index * GlyphEntry));
            if (LetterOf(BinaryPrimitives.ReadUInt32LittleEndian(entry)) is not { } letter)
            {
                continue;
            }

            var texture = BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);
            var (glyphWidth, glyphHeight) = (entry[12], entry[13]);
            glyphs[letter] = new Glyph(texture / 4, texture % 4, BinaryPrimitives.ReadUInt16LittleEndian(entry[8..]), BinaryPrimitives.ReadUInt16LittleEndian(entry[10..]),
                glyphWidth, glyphHeight, glyphWidth + (sbyte)entry[14], (sbyte)entry[15]);
        }

        var kerning = new Dictionary<(int, int), int>();
        if (kerningTable > 0 && kerningTable + 16 <= descriptor.Length)
        {
            var pairs = (int)BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(kerningTable + 4));
            for (var index = 0; index < pairs && kerningTable + 16 + ((index + 1) * KerningEntry) <= descriptor.Length; index++)
            {
                var entry = descriptor.AsSpan(kerningTable + 16 + (index * KerningEntry));
                if (LetterOf(BinaryPrimitives.ReadUInt32LittleEndian(entry)) is { } left && LetterOf(BinaryPrimitives.ReadUInt32LittleEndian(entry[4..])) is { } right)
                {
                    kerning[(left, right)] = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
                }
            }
        }

        return new GameFont(size, lineHeight, ascent, width, glyphs, kerning, pages);
    }

    // An atlas texture's pixels, or nothing if it is not the sixteen-bit kind fonts use.
    public static ushort[]? AtlasOf(byte[] texture)
    {
        if (texture.Length < AtlasHeader || BinaryPrimitives.ReadUInt32LittleEndian(texture.AsSpan(4)) != AtlasFormat)
        {
            return null;
        }

        var (width, height) = (BinaryPrimitives.ReadUInt16LittleEndian(texture.AsSpan(8)), BinaryPrimitives.ReadUInt16LittleEndian(texture.AsSpan(10)));
        var pixels = new ushort[width * height];
        if (texture.Length < AtlasHeader + (pixels.Length * 2))
        {
            return null;
        }

        Buffer.BlockCopy(texture, AtlasHeader, pixels, 0, pixels.Length * 2);
        return pixels;
    }

    public Glyph? GlyphOf(int letter) => glyphs.GetValueOrDefault(letter) ?? (char.IsLower((char)letter) ? glyphs.GetValueOrDefault(char.ToUpperInvariant((char)letter)) : null);

    public int KerningOf(int left, int right) => kerning.GetValueOrDefault((left, right));

    // How much of a letter covers one of its pixels, from nought to one.
    public float CoverageOf(Glyph glyph, int x, int y)
    {
        if (x < 0 || y < 0 || x >= glyph.Width || y >= glyph.Height || pages(glyph.Page) is not { } atlas)
        {
            return 0f;
        }

        var at = ((glyph.Y + y) * atlasWidth) + glyph.X + x;
        return at < atlas.Length ? ((atlas[at] >> ChannelShifts[glyph.Channel]) & 0xF) / 15f : 0f;
    }

    // The descriptor keeps each letter's UTF-8 bytes in one number, the first byte highest.
    private static int? LetterOf(uint packed)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, packed);
        var start = bytes.IndexOfAnyExcept((byte)0);
        if (start < 0)
        {
            return null;
        }

        return Rune.DecodeFromUtf8(bytes[start..], out var rune, out var used) == System.Buffers.OperationStatus.Done && used == 4 - start ? rune.Value : null;
    }
}
