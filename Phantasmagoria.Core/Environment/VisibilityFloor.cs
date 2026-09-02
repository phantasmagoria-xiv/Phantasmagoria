using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public static class VisibilityFloor
{
    // Provisional until measured in game: the limits that keep a scene dark or hazy but never blinding.
    public const float MinimumAmbientLuminance = 0.02f;
    public const float MaximumFogOpacity = 0.9f;

    private static readonly Vector3 LuminanceWeights = new(0.2126f, 0.7152f, 0.0722f);

    // The game's own grade is left as it is unless something speaks for the grade.
    public static EnvironmentSample Enforce(EnvironmentSample sample, bool gradeSpoken = true) => sample with
    {
        Fog = sample.Fog with { Opacity = Math.Min(Finite(sample.Fog.Opacity), MaximumFogOpacity) },
        Ambient = sample.Ambient with { Color = LiftToMinimumLuminance(sample.Ambient.Color) },
        Grade = gradeSpoken ? GradeLimits.Enforce(sample.Grade) : sample.Grade,
    };

    public static float LuminanceOf(Vector3 color) => Vector3.Dot(color, LuminanceWeights);

    private static Vector3 LiftToMinimumLuminance(Vector3 color)
    {
        color = Vector3.Max(Finite(color), Vector3.Zero);
        var shortfall = MinimumAmbientLuminance - LuminanceOf(color);
        return shortfall > 0f ? color + new Vector3(shortfall) : color;
    }

    private static float Finite(float value) => float.IsFinite(value) ? value : 0f;

    private static Vector3 Finite(Vector3 value) => new(Finite(value.X), Finite(value.Y), Finite(value.Z));
}
