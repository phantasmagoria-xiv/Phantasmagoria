using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Text;

namespace Phantasmagoria.Ui.Widgets;

// Everything about how a sign's words are drawn, as rows of a property grid. Returns the sign as edited.
internal static class SignControls
{
    private static readonly (TextFont Font, string Name)[] Fonts =
    [
        (TextFont.Jupiter, "Jupiter (serif capitals)"),
        (TextFont.Axis, "Axis (the game's own text)"),
        (TextFont.TrumpGothic, "Trump Gothic (tall and narrow)"),
        (TextFont.Miedinger, "Miedinger (wide and square)"),
    ];

    private static readonly (TextAlign Align, string Name)[] Aligns = [(TextAlign.Left, "Left"), (TextAlign.Centre, "Centre"), (TextAlign.Right, "Right")];

    // The starting points offered for a new sign.
    public static readonly (string Name, TextSign Sign)[] Starters =
    [
        ("Plain", new TextSign { Words = "Welcome" }),
        ("Neon", new TextSign { Words = "Open", Font = TextFont.TrumpGothic, Colour = 0xFF60D0FF, GlowColour = 0xFF3090A0, Glow = 0.3f, SelfLit = 0.9f, Italic = true }),
        ("Shop sign", new TextSign { Words = "The Moonlit Bar", Colour = 0xF2E4C0FF, BackingColour = 0x2A1C14E6, Outline = 0.04f, OutlineColour = 0x0A0604FF }),
        ("Plaque", new TextSign { Words = "Est. 2026", Font = TextFont.Miedinger, Colour = 0xE8C66AFF, FadeTo = 0xA07830FF, Outline = 0.05f, Shadow = 0.06f, LetterSpacing = 0.12f }),
        ("Notice", new TextSign { Words = "Drinks · 5k gil\nDances · free", Font = TextFont.Axis, Align = TextAlign.Left, Colour = 0xF0F4FFFF, BackingColour = 0x101830D0, Bold = true }),
    ];

    // For the card of the selection: the words, their colour, and the haze round them.
    public static TextSign DrawShort(TextSign sign, bool brief)
    {
        sign = Colour(Words(sign));
        return (brief ? sign : Glow(sign)).Clean();
    }

    private static TextSign Words(TextSign sign)
    {
        var words = sign.Words;
        PropertyGrid.Row("Words", $"Up to {TextSign.MostLines} lines, {TextSign.LongestWords} letters. Missing letters show as ?.");
        ImGui.InputTextMultiline("##words", ref words, TextSign.LongestWords * 4, new Vector2(-1, ImGui.GetTextLineHeight() * 3.4f));
        return sign with { Words = TextSign.CleanWords(words) };
    }

    private static TextSign Colour(TextSign sign)
    {
        PropertyGrid.Row("Colour");
        return sign with { Colour = Colour("##colour", sign.Colour, alpha: false) };
    }

    private static TextSign Glow(TextSign sign)
    {
        PropertyGrid.Row("Glow", "Pair with Shines for neon.");
        (var glowColour, var glow) = Effect("glow", sign.GlowColour, sign.Glow, TextSign.WidestGlow, sign.Colour & 0xFFFFFF00 | 0xA0, 0.25f);
        return sign with { GlowColour = glowColour, Glow = glow };
    }

    public static TextSign Draw(TextSign sign)
    {
        sign = Words(sign);

        PropertyGrid.Row("Font");
        sign = sign with { Font = Choice("##font", Fonts, sign.Font) };
        PropertyGrid.Row("Align");
        sign = sign with { Align = Choice("##align", Aligns, sign.Align) };

        var bold = sign.Bold;
        var italic = sign.Italic;
        PropertyGrid.Row("Style");
        ImGui.Checkbox("Bold", ref bold);
        ImGui.SameLine();
        ImGui.Checkbox("Italic", ref italic);
        sign = sign with { Bold = bold, Italic = italic };

        sign = Colour(sign);
        PropertyGrid.Row("Fade to", "Top to bottom.");
        sign = sign with { FadeTo = Optional("fade", sign.FadeTo, sign.Colour) };

        PropertyGrid.Row("Outline", "Thickness in letter heights.");
        (var outlineColour, var outline) = Effect("outline", sign.OutlineColour, sign.Outline, TextSign.ThickestOutline, TextSign.Black, 0.06f);
        sign = sign with { OutlineColour = outlineColour, Outline = outline };
        PropertyGrid.Row("Shadow");
        (var shadowColour, var shadow) = Effect("shadow", sign.ShadowColour, sign.Shadow, TextSign.LongestShadow, 0x000000B0, 0.06f);
        sign = sign with { ShadowColour = shadowColour, Shadow = shadow };
        sign = Glow(sign);
        PropertyGrid.Row("Backing", "A rounded panel behind the words.");
        sign = sign with { BackingColour = Optional("backing", sign.BackingColour, 0x101010D0) };

        var spacing = new Vector2(sign.LetterSpacing, sign.LineSpacing);
        PropertyGrid.Row("Spacing", "Letters (in letter heights), lines (in lines).");
        ImGui.DragFloat2("##spacing", ref spacing, 0.005f, TextSign.TightestLetters, TextSign.LoosestLines, "%.2f");
        sign = sign with { LetterSpacing = spacing.X, LineSpacing = spacing.Y };

        var shines = sign.SelfLit;
        PropertyGrid.Row("Shines", "Lit in their own colour, readable in the dark. None: scene light only.");
        ImGui.SliderFloat("##shines", ref shines, 0f, 1f, shines <= 0f ? "None" : "%.2f");
        var faces = sign.FacesViewer;
        PropertyGrid.Row("Face the viewer", "Turns to each guest's camera, ignoring its rotation.");
        ImGui.Checkbox("##faces", ref faces);
        return (sign with { SelfLit = shines, FacesViewer = faces }).Clean();
    }

    private static T Choice<T>(string id, (T Value, string Name)[] choices, T current) where T : struct, Enum
    {
        var index = Math.Max(0, Array.FindIndex(choices, choice => choice.Value.Equals(current)));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo(id, choices[index].Name))
        {
            foreach (var (value, name) in choices)
            {
                if (ImGui.Selectable(name, value.Equals(current)))
                {
                    current = value;
                }
            }

            ImGui.EndCombo();
        }

        return current;
    }

    // An effect that is on or off, with its colour and how big it is.
    private static (uint Colour, float Size) Effect(string id, uint colour, float size, float largest, uint usual, float usualSize)
    {
        var on = size > 0f && TextSign.IsOn(colour);
        if (ImGui.Checkbox($"##{id}-on", ref on))
        {
            (colour, size) = on ? (TextSign.IsOn(colour) ? colour : usual, size > 0f ? size : usualSize) : (colour, 0f);
        }

        if (!on)
        {
            return (colour, 0f);
        }

        ImGui.SameLine();
        colour = Colour($"##{id}-colour", colour, alpha: true);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderFloat($"##{id}-size", ref size, 0.01f, largest, "%.2f");
        return (colour, size);
    }

    private static uint Optional(string id, uint colour, uint usual)
    {
        var on = TextSign.IsOn(colour);
        if (ImGui.Checkbox($"##{id}-on", ref on))
        {
            colour = on ? usual : 0;
        }

        if (on)
        {
            ImGui.SameLine();
            colour = Colour($"##{id}-colour", colour, alpha: true);
        }

        return colour;
    }

    private static uint Colour(string id, uint colour, bool alpha)
    {
        var value = new Vector4((colour >> 24) & 0xFF, (colour >> 16) & 0xFF, (colour >> 8) & 0xFF, colour & 0xFF) / 255f;
        var flags = ImGuiColorEditFlags.NoInputs | (alpha ? ImGuiColorEditFlags.AlphaBar : ImGuiColorEditFlags.NoAlpha);
        if (!ImGui.ColorEdit4(id, ref value, flags))
        {
            return colour;
        }

        uint Channel(float part, int shift) => (uint)Math.Clamp((int)MathF.Round(part * 255f), 0, 255) << shift;
        return Channel(value.X, 24) | Channel(value.Y, 16) | Channel(value.Z, 8) | (alpha ? Math.Max(1u, Channel(value.W, 0)) : 0xFF);
    }
}
