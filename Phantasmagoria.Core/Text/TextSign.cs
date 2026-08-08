using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Phantasmagoria.Core.Text;

public enum TextFont
{
    Axis,
    Jupiter,
    TrumpGothic,
    Miedinger,
}

public enum TextAlign
{
    Centre,
    Left,
    Right,
}

// Words drawn onto a panel in one of the game's fonts. Colours are 0xRRGGBBAA, and an alpha of none turns an effect off.
// Outline, shadow and glow are measured in letter heights. Letter spacing too, and line spacing in lines.
public sealed record TextSign
{
    public const int LongestWords = 240;
    public const int MostLines = 6;
    public const float ThickestOutline = 0.2f;
    public const float LongestShadow = 0.3f;
    public const float WidestGlow = 0.5f;
    public const float TightestLetters = -0.2f;
    public const float LoosestLetters = 1f;
    public const float TightestLines = 0.5f;
    public const float LoosestLines = 3f;

    public const uint White = 0xFFFFFFFF;
    public const uint Black = 0x000000FF;

    public string Words { get; init; } = "Welcome";
    public TextFont Font { get; init; } = TextFont.Jupiter;
    public TextAlign Align { get; init; } = TextAlign.Centre;
    public uint Colour { get; init; } = White;
    public uint FadeTo { get; init; }
    public uint OutlineColour { get; init; } = Black;
    public float Outline { get; init; }
    public uint ShadowColour { get; init; } = 0x000000B0;
    public float Shadow { get; init; }
    public uint GlowColour { get; init; }
    public float Glow { get; init; }
    public uint BackingColour { get; init; }
    public float LetterSpacing { get; init; }
    public float LineSpacing { get; init; } = 1f;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public bool FacesViewer { get; init; }
    public float SelfLit { get; init; }

    public static bool IsOn(uint colour) => (colour & 0xFF) != 0;

    // Within what the server allows: words of a few plain lines, and effects small enough to still read as letters.
    public TextSign Clean() => this with
    {
        Words = CleanWords(Words),
        Font = Enum.IsDefined(Font) ? Font : TextFont.Jupiter,
        Align = Enum.IsDefined(Align) ? Align : TextAlign.Centre,
        Outline = Within(Outline, 0f, ThickestOutline),
        Shadow = Within(Shadow, 0f, LongestShadow),
        Glow = Within(Glow, 0f, WidestGlow),
        LetterSpacing = Within(LetterSpacing, TightestLetters, LoosestLetters),
        LineSpacing = LineSpacing == 0f ? 1f : Within(LineSpacing, TightestLines, LoosestLines),
        SelfLit = Within(SelfLit, 0f, 1f),
    };

    public bool HasWords => Words.Trim().Length > 0;

    public bool LightsItself => SelfLit > 0f;

    // Names what the panel shows, so the same drawing is made once however many signs show it. Turning to the
    // viewer changes nothing drawn. Worked out once per sign, as a stage asks for it every frame.
    public string Drawing => Drawings.GetValue(this, sign => Digest(
        sign.Words, sign.Font, sign.Align, sign.Colour, sign.FadeTo, sign.OutlineColour, sign.Outline, sign.ShadowColour, sign.Shadow,
        sign.GlowColour, sign.Glow, sign.BackingColour, sign.LetterSpacing, sign.LineSpacing, sign.Bold, sign.Italic));

    // The letters alone, shining by how far the sign lights itself.
    public string LitDrawing => LitDrawings.GetValue(this, sign => Digest(sign.Drawing, "lit", sign.SelfLit));

    // How brightly the letters shine, in their own colour. A fade shines halfway between its two.
    public Vector3 Shine
    {
        get
        {
            static Vector3 Rgb(uint colour) => new Vector3((colour >> 24) & 0xFF, (colour >> 16) & 0xFF, (colour >> 8) & 0xFF) / 255f;
            var colour = IsOn(FadeTo) ? (Rgb(Colour) + Rgb(FadeTo)) / 2f : Rgb(Colour);
            return colour * SelfLit;
        }
    }

    private static readonly ConditionalWeakTable<TextSign, string> Drawings = [];
    private static readonly ConditionalWeakTable<TextSign, string> LitDrawings = [];

    private static string Digest(params object[] parts) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('|', parts.Select(part => Convert.ToString(part, CultureInfo.InvariantCulture))))));

    public static string CleanWords(string words)
    {
        var lines = words.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(line => new string([.. line.Where(letter => !char.IsControl(letter))]))
            .Take(MostLines);
        var joined = string.Join('\n', lines);
        return joined.Length <= LongestWords ? joined : joined[..LongestWords];
    }

    private static float Within(float value, float least, float most) => float.IsFinite(value) ? Math.Clamp(value, least, most) : least;
}
