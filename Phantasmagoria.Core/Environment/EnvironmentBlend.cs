using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public static class EnvironmentBlend
{
    private const float SwitchPoint = 0.5f;

    public static EnvironmentSample Toward(EnvironmentSample real, EnvironmentOverride target, float weight)
    {
        weight = Math.Clamp(weight, 0f, 1f);

        return new EnvironmentSample(
            target.Fog is { } fog ? Mix(real.Fog, fog, weight) : real.Fog,
            target.Ambient is { } ambient ? Mix(real.Ambient, ambient, weight) : real.Ambient,
            Switch(real.SkyTextureId, target.SkyTextureId, weight),
            target.Sun is { } sun ? Mix(real.Sun, sun, weight) : real.Sun,
            target.Stars is { } stars ? Mix(real.Stars, stars, weight) : real.Stars,
            target.Clouds is { } clouds ? Mix(real.Clouds, clouds, weight) : real.Clouds,
            target.Rain is { } rain ? Mix(real.Rain, rain, weight) : real.Rain,
            target.Particles is { } particles ? Mix(real.Particles, particles, weight) : real.Particles,
            target.Wind is { } wind ? Mix(real.Wind, wind, weight) : real.Wind);
    }

    public static T Switch<T>(T real, T? target, float weight)
        where T : struct =>
        target is { } chosen && weight >= SwitchPoint ? chosen : real;

    private static FogLook Mix(FogLook from, FogLook to, float weight) => new(
        Vector4.Lerp(from.Color, to.Color, weight),
        float.Lerp(from.Distance, to.Distance, weight),
        float.Lerp(from.Thickness, to.Thickness, weight),
        float.Lerp(from.Opacity, to.Opacity, weight));

    private static AmbientLook Mix(AmbientLook from, AmbientLook to, float weight) => new(
        Vector3.Lerp(from.Color, to.Color, weight),
        float.Lerp(from.Saturation, to.Saturation, weight));

    private static SunLook Mix(SunLook from, SunLook to, float weight) => new(
        Vector3.Lerp(from.SunlightColor, to.SunlightColor, weight),
        Vector3.Lerp(from.MoonlightColor, to.MoonlightColor, weight));

    private static StarLook Mix(StarLook from, StarLook to, float weight) => new(
        float.Lerp(from.ConstellationIntensity, to.ConstellationIntensity, weight),
        float.Lerp(from.ConstellationCount, to.ConstellationCount, weight),
        float.Lerp(from.StarCount, to.StarCount, weight),
        float.Lerp(from.GalaxyIntensity, to.GalaxyIntensity, weight),
        float.Lerp(from.StarIntensity, to.StarIntensity, weight),
        Vector4.Lerp(from.MoonColor, to.MoonColor, weight),
        float.Lerp(from.MoonBrightness, to.MoonBrightness, weight));

    private static CloudLook Mix(CloudLook from, CloudLook to, float weight) => new(
        Vector3.Lerp(from.PrimaryColor, to.PrimaryColor, weight),
        Vector3.Lerp(from.SecondaryColor, to.SecondaryColor, weight),
        float.Lerp(from.ShadowStop, to.ShadowStop, weight),
        float.Lerp(from.Height, to.Height, weight),
        Switch(from.TextureId, to.TextureId, weight),
        Switch(from.SideTextureId, to.SideTextureId, weight));

    private static RainLook Mix(RainLook from, RainLook to, float weight) => new(
        float.Lerp(from.Raindrops, to.Raindrops, weight),
        float.Lerp(from.Intensity, to.Intensity, weight),
        float.Lerp(from.Weight, to.Weight, weight),
        float.Lerp(from.Scatter, to.Scatter, weight),
        float.Lerp(from.Size, to.Size, weight),
        Vector4.Lerp(from.Color, to.Color, weight));

    private static ParticleLook Mix(ParticleLook from, ParticleLook to, float weight)
    {
        var carriesTargetTexture = weight >= SwitchPoint;
        var fadeThroughNothing = Math.Abs(weight - SwitchPoint) / SwitchPoint;
        var texturesDiffer = from.TextureId != to.TextureId;

        return new ParticleLook(
            texturesDiffer
                ? (carriesTargetTexture ? to.Intensity : from.Intensity) * fadeThroughNothing
                : float.Lerp(from.Intensity, to.Intensity, weight),
            float.Lerp(from.Weight, to.Weight, weight),
            float.Lerp(from.Spread, to.Spread, weight),
            float.Lerp(from.Speed, to.Speed, weight),
            float.Lerp(from.Size, to.Size, weight),
            Vector4.Lerp(from.Color, to.Color, weight),
            float.Lerp(from.Glow, to.Glow, weight),
            float.Lerp(from.Spin, to.Spin, weight),
            carriesTargetTexture ? to.TextureId : from.TextureId);
    }

    private static WindLook Mix(WindLook from, WindLook to, float weight) => new(
        float.Lerp(from.Direction, to.Direction, weight),
        float.Lerp(from.Angle, to.Angle, weight),
        float.Lerp(from.Speed, to.Speed, weight));
}
