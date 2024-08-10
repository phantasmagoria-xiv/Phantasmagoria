using System.Numerics;

namespace Phantasmagoria.Core.Lights;

public static class LightAnimator
{
    public const float MaximumBrightnessCyclesPerSecond = 3f;

    public static LightLook Evaluate(LightLook rest, LightAnimation animation, double seconds, int seed)
    {
        var depth = Math.Clamp(animation.Depth, 0f, 1f);

        return animation.Kind switch
        {
            LightAnimationKind.Flicker => Dim(rest, depth * SmoothNoise(seconds * SafeBrightnessRate(animation), seed)),
            LightAnimationKind.Pulse => Dim(rest, depth * Wave(seconds * SafeBrightnessRate(animation), seed)),
            LightAnimationKind.ColourCycle => rest with { Color = RotateHue(rest.Color, seconds * animation.CyclesPerSecond, seed) },
            _ => rest,
        };
    }

    private static float SafeBrightnessRate(LightAnimation animation) =>
        Math.Clamp(animation.CyclesPerSecond, 0f, MaximumBrightnessCyclesPerSecond);

    private static LightLook Dim(LightLook rest, float amount) => rest with { Intensity = rest.Intensity * (1f - amount) };

    private static float Wave(double cycles, int seed) =>
        0.5f - 0.5f * (float)Math.Cos((cycles + PhaseOf(seed)) * Math.Tau);

    private static float SmoothNoise(double cycles, int seed)
    {
        var position = cycles + PhaseOf(seed) * 1000d;
        var cell = Math.Floor(position);
        var blend = (float)(position - cell);
        blend = blend * blend * (3f - 2f * blend);
        return float.Lerp(HashToUnit((long)cell, seed), HashToUnit((long)cell + 1, seed), blend);
    }

    private static Vector3 RotateHue(Vector3 color, double turns, int seed)
    {
        var angle = (float)((turns + PhaseOf(seed)) * Math.Tau);
        var rotation = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(Vector3.One), angle);
        return Vector3.Clamp(Vector3.Transform(color, rotation), Vector3.Zero, Vector3.One);
    }

    private static double PhaseOf(int seed) => HashToUnit(seed, 0);

    private static float HashToUnit(long value, int seed)
    {
        unchecked
        {
            var hash = (ulong)value * 0x9E3779B97F4A7C15UL + (ulong)seed * 0xC2B2AE3D27D4EB4FUL;
            hash ^= hash >> 29;
            hash *= 0xBF58476D1CE4E5B9UL;
            hash ^= hash >> 32;
            return (hash & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
