using System.Numerics;

namespace Phantasmagoria.Core.Lights;

public readonly record struct LightLook(Vector3 Color, float Intensity, float Range, float FalloffFactor, float ConeAngleDegrees)
{
    public static readonly LightLook WarmCandle = new(new Vector3(1f, 0.62f, 0.28f), Intensity: 6f, Range: 6f, FalloffFactor: 1f, ConeAngleDegrees: 45f);
}
