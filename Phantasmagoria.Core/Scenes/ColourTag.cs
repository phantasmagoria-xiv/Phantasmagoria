using System.Numerics;

namespace Phantasmagoria.Core.Scenes;

// The colours an item can be tagged with. A tag travels as its number, so the list only ever grows at the end.
public static class ColourTag
{
    public const int None = 0;
    public const int Count = 8;

    private static readonly (string Name, Vector3 Colour)[] Palette =
    [
        ("Red", Rgb(0xff7a85)),
        ("Orange", Rgb(0xffa15c)),
        ("Yellow", Rgb(0xffcf6b)),
        ("Green", Rgb(0x5fd39a)),
        ("Teal", Rgb(0x4fd1d9)),
        ("Blue", Rgb(0x6ea8ff)),
        ("Purple", Rgb(0xb48cff)),
        ("Pink", Rgb(0xff8fd0)),
    ];

    public static IEnumerable<int> All => Enumerable.Range(1, Count);

    public static int Clean(int tag) => tag is >= 1 and <= Count ? tag : None;

    public static string NameOf(int tag) => Clean(tag) == None ? "No tag" : Palette[tag - 1].Name;

    public static Vector3? ColourOf(int tag) => Clean(tag) == None ? null : Palette[tag - 1].Colour;

    private static Vector3 Rgb(uint hex) => new(((hex >> 16) & 0xff) / 255f, ((hex >> 8) & 0xff) / 255f, (hex & 0xff) / 255f);
}
