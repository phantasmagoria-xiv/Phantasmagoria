using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Phantasmagoria.Ui.Theme;

// The colours of the Phantasmagoria website, so the studio and the website read as one product.
internal static class Palette
{
    public static readonly Vector4 Base = Rgb(0x0e0f13);
    public static readonly Vector4 Raised = Rgb(0x171922);
    public static readonly Vector4 Lifted = Rgb(0x20232f);
    public static readonly Vector4 Pressed = Rgb(0x2a2e3d);
    public static readonly Vector4 Border = Rgb(0x262a36);
    public static readonly Vector4 Text = Rgb(0xe8e9ee);
    public static readonly Vector4 Muted = Rgb(0x9aa0b0);
    public static readonly Vector4 Accent = Rgb(0xb48cff);
    public static readonly Vector4 Good = Rgb(0x5fd39a);
    public static readonly Vector4 Bad = Rgb(0xff7a85);
    public static readonly Vector4 Caution = Rgb(0xffcf6b);
    public static readonly Vector4 Cool = Rgb(0x6fb1ff);
    public static readonly Vector4 Clear = Vector4.Zero;

    public static Vector4 Faded(Vector4 colour, float opacity) => colour with { W = opacity };

    public static uint Packed(Vector4 colour) => ImGui.ColorConvertFloat4ToU32(colour);

    private static Vector4 Rgb(uint hex) =>
        new(((hex >> 16) & 0xff) / 255f, ((hex >> 8) & 0xff) / 255f, (hex & 0xff) / 255f, 1f);
}
