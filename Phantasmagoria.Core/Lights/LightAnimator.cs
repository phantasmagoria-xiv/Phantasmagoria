using System.Numerics;

namespace Phantasmagoria.Core.Lights;

public static class LightAnimator
{
    public const float MaximumBrightnessCyclesPerSecond = 3f;

    // A light on its own, running at its own rate from a clock of the caller's choosing.
    public static LightLook Evaluate(LightLook rest, LightAnimation animation, double seconds, int seed)
    {
        var rate = animation.Kind == LightAnimationKind.ColourCycle ? animation.CyclesPerSecond : SafeBrightnessRate(animation);
        return AtCycle(rest, animation, seconds * rate, seed, inStep: false);
    }

    // Flicker, pulse and colour cycle at a point in their cycles. In step, lights share the moment a cycle starts;
    // out of step, each starts where its seed puts it.
    public static LightLook AtCycle(LightLook rest, LightAnimation animation, double cycles, int seed, bool inStep)
    {
        var depth = Math.Clamp(animation.Depth, 0f, 1f);
        var start = inStep ? 0d : PhaseOf(seed);

        return animation.Kind switch
        {
            LightAnimationKind.Flicker => Dim(rest, depth * SmoothNoise(cycles + start * 1000d, seed)),
            LightAnimationKind.Pulse => Dim(rest, depth * Wave(cycles + start)),
            LightAnimationKind.ColourCycle => rest with { Color = RotateHue(rest.Color, cycles + start) },
            _ => rest,
        };
    }

    public static LightLook Lit(LightLook rest, float depth, float level) =>
        Dim(rest, Math.Clamp(depth, 0f, 1f) * (1f - Math.Clamp(level, 0f, 1f)));

    public static int SeedOf(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);
        var seed = 0;
        for (var index = 0; index < bytes.Length; index++)
        {
            seed = unchecked(seed * 31 + bytes[index]);
        }

        return seed;
    }

    public static float HashToUnit(long value, int seed)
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

    private static float SafeBrightnessRate(LightAnimation animation) =>
        Math.Clamp(animation.CyclesPerSecond, 0f, MaximumBrightnessCyclesPerSecond);

    private static LightLook Dim(LightLook rest, float amount) => rest with { Intensity = rest.Intensity * (1f - amount) };

    private static float Wave(double cycles) => 0.5f - 0.5f * (float)Math.Cos(cycles * Math.Tau);

    private static float SmoothNoise(double position, int seed)
    {
        var cell = Math.Floor(position);
        var blend = (float)(position - cell);
        blend = blend * blend * (3f - 2f * blend);
        return float.Lerp(HashToUnit((long)cell, seed), HashToUnit((long)cell + 1, seed), blend);
    }

    private static Vector3 RotateHue(Vector3 color, double turns)
    {
        var angle = (float)((turns - Math.Floor(turns)) * Math.Tau);
        var rotation = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(Vector3.One), angle);
        return Vector3.Clamp(Vector3.Transform(color, rotation), Vector3.Zero, Vector3.One);
    }

    private static double PhaseOf(int seed) => HashToUnit(seed, 0);
}
