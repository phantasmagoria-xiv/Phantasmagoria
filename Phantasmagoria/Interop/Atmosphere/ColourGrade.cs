using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Phantasmagoria.Core.Environment;
using GameEnvState = FFXIVClientStructs.FFXIV.Client.Graphics.Environment.EnvState;
using GameVector4 = FFXIVClientStructs.FFXIV.Common.Math.Vector4;

namespace Phantasmagoria.Interop.Atmosphere;

// The colour filter in the rendered environment state, read and written by the environment hook after the game's
// own copy, which is where the game then builds the post-effect matrix from. The members are ClientStructs' own;
// the curve's last two and the dark-area members are left as the game has them, and so is its invert.
internal static unsafe class ColourGrade
{
    public const int KnownFilterSize = 0x5C;

    public static readonly int FilterOffset = OffsetOfTheFilter();

    // Whether this build of ClientStructs still describes the filter as it was when the grade was written for it.
    public static bool LayoutIsKnown =>
        sizeof(EnvColorFilterParameters) == KnownFilterSize && FilterOffset >= 0 && FilterOffset + KnownFilterSize <= sizeof(GameEnvState);

    // A filter the game does not draw (no strength) is no grade. One drawn at part strength counts for that part.
    public static GradeLook Sample(in EnvColorFilterParameters filter)
    {
        var strength = Math.Min(filter.Strength, 1f);
        if (!(strength > 0f))
        {
            return GradeLook.Neutral;
        }

        return new GradeLook(
            filter.Hue * strength,
            filter.Saturation * strength,
            filter.Brightness * strength,
            filter.Contrast * strength,
            filter.TintColor,
            filter.TintStrength * strength,
            filter.Sepia * strength,
            filter.Monochrome * strength,
            filter.Curve.X * strength,
            (1f - filter.Curve.Y) * strength);
    }

    public static void Apply(ref EnvColorFilterParameters filter, GradeLook grade)
    {
        filter.Hue = grade.Hue;
        filter.Saturation = grade.Saturation;
        filter.Brightness = grade.Brightness;
        filter.Contrast = grade.Contrast;
        filter.TintColor = grade.TintColor;
        filter.TintStrength = grade.TintStrength;
        filter.Sepia = grade.Sepia;
        filter.Monochrome = grade.Monochrome;
        filter.Curve = new GameVector4(grade.Crush, 1f - grade.Gain, filter.Curve.Z, filter.Curve.W);
        filter.Strength = 1f;
    }

    private static int OffsetOfTheFilter()
    {
        GameEnvState state = default;
        return (int)((byte*)&state.ColorFilter - (byte*)&state);
    }
}
