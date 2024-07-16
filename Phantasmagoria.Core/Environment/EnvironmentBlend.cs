using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public static class EnvironmentBlend
{
    public static EnvironmentSample Toward(EnvironmentSample real, EnvironmentOverride target, float weight)
    {
        weight = Math.Clamp(weight, 0f, 1f);

        return new EnvironmentSample(
            target.Fog is { } fog ? Mix(real.Fog, fog, weight) : real.Fog,
            target.Ambient is { } ambient ? Mix(real.Ambient, ambient, weight) : real.Ambient);
    }

    private static FogLook Mix(FogLook from, FogLook to, float weight) => new(
        Vector4.Lerp(from.Color, to.Color, weight),
        float.Lerp(from.Distance, to.Distance, weight),
        float.Lerp(from.Thickness, to.Thickness, weight),
        float.Lerp(from.Opacity, to.Opacity, weight));

    private static AmbientLook Mix(AmbientLook from, AmbientLook to, float weight) => new(
        Vector3.Lerp(from.Color, to.Color, weight),
        float.Lerp(from.Saturation, to.Saturation, weight));
}
