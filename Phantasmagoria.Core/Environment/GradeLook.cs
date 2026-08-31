using System.Numerics;

namespace Phantasmagoria.Core.Environment;

// The game's colour filter over the whole view, as changes from normal: every member at zero is no grade at all,
// so a look saved before grades existed reads as neutral. Hue is in degrees (inferred: the game's own files go to 10).
// Crush raises the black point of the filter's curve and Gain lowers its white point.
public readonly record struct GradeLook(
    float Hue,
    float Saturation,
    float Brightness,
    float Contrast,
    Vector3 TintColor,
    float TintStrength,
    float Sepia,
    float Monochrome,
    float Crush = 0f,
    float Gain = 0f)
{
    public static readonly GradeLook Neutral = default;

    public bool IsNeutral => Hue == 0f && Saturation == 0f && Brightness == 0f && Contrast == 0f
        && TintStrength == 0f && Sepia == 0f && Monochrome == 0f && Crush == 0f && Gain == 0f;

    public static GradeLook Mix(GradeLook from, GradeLook to, float weight) => new(
        float.Lerp(from.Hue, to.Hue, weight),
        float.Lerp(from.Saturation, to.Saturation, weight),
        float.Lerp(from.Brightness, to.Brightness, weight),
        float.Lerp(from.Contrast, to.Contrast, weight),
        TintBetween(from, to, weight),
        float.Lerp(from.TintStrength, to.TintStrength, weight),
        float.Lerp(from.Sepia, to.Sepia, weight),
        float.Lerp(from.Monochrome, to.Monochrome, weight),
        float.Lerp(from.Crush, to.Crush, weight),
        float.Lerp(from.Gain, to.Gain, weight));

    // A tint at no strength has no colour worth fading from: it takes the other's colour, so a grade fading in does
    // not pass through the black of an unset tint.
    private static Vector3 TintBetween(GradeLook from, GradeLook to, float weight) =>
        from.TintStrength <= 0f ? to.TintColor
        : to.TintStrength <= 0f ? from.TintColor
        : Vector3.Lerp(from.TintColor, to.TintColor, weight);
}

// What a scene may ask of the grade. Nothing here can take the view to black or white, wash it out or turn it inside
// out: brightness and contrast are held to a narrow band, the curve may only be pinched a little, and a tint is
// never darker than a dim grey. Invert is not offered at all: a negative of a night scene is nearly white.
public static class GradeLimits
{
    public const float WidestHue = 180f;
    public const float LeastBrightness = -0.5f;
    public const float MostBrightness = 0.3f;
    public const float MostContrast = 0.5f;
    public const float MostTintStrength = 0.8f;
    public const float MostCrush = 0.25f;
    public const float MostGain = 0.25f;
    public const float FaintestTint = 0.2f;

    public static GradeLook Enforce(GradeLook grade)
    {
        var tintStrength = Math.Clamp(Finite(grade.TintStrength), 0f, MostTintStrength);
        return new GradeLook(
            Math.Clamp(Finite(grade.Hue), -WidestHue, WidestHue),
            Math.Clamp(Finite(grade.Saturation), -1f, 1f),
            Math.Clamp(Finite(grade.Brightness), LeastBrightness, MostBrightness),
            Math.Clamp(Finite(grade.Contrast), -MostContrast, MostContrast),
            tintStrength > 0f ? LiftedTint(grade.TintColor) : Within(grade.TintColor),
            tintStrength,
            Math.Clamp(Finite(grade.Sepia), 0f, 1f),
            Math.Clamp(Finite(grade.Monochrome), 0f, 1f),
            Math.Clamp(Finite(grade.Crush), 0f, MostCrush),
            Math.Clamp(Finite(grade.Gain), 0f, MostGain));
    }

    public static bool IsWithin(GradeLook grade) => Enforce(grade) == grade;

    private static Vector3 LiftedTint(Vector3 tint)
    {
        tint = Within(tint);
        var luminance = VisibilityFloor.LuminanceOf(tint);
        return luminance >= FaintestTint - 1e-4f ? tint : Vector3.Lerp(tint, Vector3.One, (FaintestTint - luminance) / (1f - luminance));
    }

    private static Vector3 Within(Vector3 colour) =>
        Vector3.Clamp(new Vector3(Finite(colour.X), Finite(colour.Y), Finite(colour.Z)), Vector3.Zero, Vector3.One);

    private static float Finite(float value) => float.IsFinite(value) ? value : 0f;
}

// Roughly what a grade does to one colour, for swatches and for watching how bright the view is made. The game's own
// matrix is not known member by member, so this is a stand-in that moves the same way, not a copy of it.
public static class GradePreview
{
    private static readonly Vector3 SepiaTone = new(1.07f, 0.74f, 0.43f);

    public static Vector3 Of(GradeLook grade, Vector3 colour)
    {
        var shown = Vector3.Clamp(colour, Vector3.Zero, Vector3.One);
        var grey = VisibilityFloor.LuminanceOf(shown);
        shown = Vector3.Lerp(new Vector3(grey), shown, 1f + grade.Saturation);
        shown = Vector3.Lerp(shown, new Vector3(grey), grade.Monochrome);
        shown = Vector3.Lerp(shown, SepiaTone * grey, grade.Sepia);
        var tintGrey = Math.Max(VisibilityFloor.LuminanceOf(grade.TintColor), 0.05f);
        shown = Vector3.Lerp(shown, grade.TintColor * (grey / tintGrey), grade.TintStrength);
        shown = ((shown - new Vector3(0.5f)) * (1f + grade.Contrast)) + new Vector3(0.5f + grade.Brightness);
        shown = Rotated(shown, grade.Hue);
        var span = Math.Max(1f - grade.Gain - grade.Crush, 0.05f);
        shown = (shown - new Vector3(grade.Crush)) / span;
        return Vector3.Clamp(shown, Vector3.Zero, Vector3.One);
    }

    // How bright and how red a mid grey is made: the two things a flash is judged by.
    public static float BrightnessOf(GradeLook grade) => VisibilityFloor.LuminanceOf(Of(grade, new Vector3(0.5f)));

    public static float RedOf(GradeLook grade)
    {
        var grey = Of(grade, new Vector3(0.5f));
        return Math.Max(0f, grey.X - grey.Y - grey.Z);
    }

    // Turning about the grey axis.
    private static Vector3 Rotated(Vector3 colour, float degrees)
    {
        if (degrees == 0f)
        {
            return colour;
        }

        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180f);
        var third = (1f - cos) / 3f;
        var root = MathF.Sqrt(1f / 3f) * sin;
        return new Vector3(
            (colour.X * (cos + third)) + (colour.Y * (third - root)) + (colour.Z * (third + root)),
            (colour.X * (third + root)) + (colour.Y * (cos + third)) + (colour.Z * (third - root)),
            (colour.X * (third - root)) + (colour.Y * (third + root)) + (colour.Z * (cos + third)));
    }
}
