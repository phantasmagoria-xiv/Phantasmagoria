using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public static class EnvironmentBlend
{
    private const float SwitchPoint = 0.5f;

    public static EnvironmentSample Toward(EnvironmentSample real, EnvironmentOverride target, float weight) =>
        Toward(real, target, weight, Math.Clamp(weight, 0f, 1f) >= SwitchPoint);

    // As above, with whether a sky or a texture has been taken yet decided by the caller instead of at halfway.
    public static EnvironmentSample Toward(EnvironmentSample real, EnvironmentOverride target, float weight, bool switched)
    {
        weight = Math.Clamp(weight, 0f, 1f);

        return new EnvironmentSample(
            target.Fog is { } fog ? Mix(real.Fog, fog, weight) : real.Fog,
            target.Ambient is { } ambient ? Mix(real.Ambient, ambient, weight) : real.Ambient,
            target.SkyTextureId is { } sky && switched ? sky : real.SkyTextureId,
            target.Sun is { } sun ? Mix(real.Sun, sun, weight) : real.Sun,
            target.Stars is { } stars ? Mix(real.Stars, stars, weight) : real.Stars,
            target.Clouds is { } clouds ? Mix(real.Clouds, clouds, weight, switched) : real.Clouds,
            target.Rain is { } rain ? Mix(real.Rain, rain, weight) : real.Rain,
            target.Particles is { } particles ? Mix(real.Particles, particles, weight, switched) : real.Particles,
            target.Wind is { } wind ? Mix(real.Wind, wind, weight) : real.Wind,
            target.Grade is { } grade ? GradeLook.Mix(real.Grade, grade, weight) : real.Grade);
    }

    // From the game's own toward a look staged at full strength, in the parts something has spoken for and no others.
    public static EnvironmentSample Between(EnvironmentSample real, EnvironmentSample staged, LookParts spoken, float weight)
    {
        weight = Math.Clamp(weight, 0f, 1f);
        var switched = weight >= SwitchPoint;
        bool Speaks(LookParts part) => (spoken & part) != LookParts.None;

        return new EnvironmentSample(
            Speaks(LookParts.Fog) ? Mix(real.Fog, staged.Fog, weight) : real.Fog,
            Speaks(LookParts.Ambient) ? Mix(real.Ambient, staged.Ambient, weight) : real.Ambient,
            Speaks(LookParts.Sky) && switched ? staged.SkyTextureId : real.SkyTextureId,
            Speaks(LookParts.Sun) ? Mix(real.Sun, staged.Sun, weight) : real.Sun,
            Speaks(LookParts.Stars) ? Mix(real.Stars, staged.Stars, weight) : real.Stars,
            Speaks(LookParts.Clouds) ? Mix(real.Clouds, staged.Clouds, weight, switched) : real.Clouds,
            Speaks(LookParts.Rain) ? Mix(real.Rain, staged.Rain, weight) : real.Rain,
            Speaks(LookParts.Particles) ? Mix(real.Particles, staged.Particles, weight, switched) : real.Particles,
            Speaks(LookParts.Wind) ? Mix(real.Wind, staged.Wind, weight) : real.Wind,
            Speaks(LookParts.Grade) ? GradeLook.Mix(real.Grade, staged.Grade, weight) : real.Grade);
    }

    public static T Switch<T>(T real, T? target, float weight)
        where T : struct =>
        target is { } chosen && weight >= SwitchPoint ? chosen : real;

    // What cannot be mixed at all is taken from halfway in, and nothing of it before. Null is the game's own.
    public static T? Take<T>(T? target, float weight)
        where T : class =>
        weight >= SwitchPoint ? target : null;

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

    private static CloudLook Mix(CloudLook from, CloudLook to, float weight, bool switched) => new(
        Vector3.Lerp(from.PrimaryColor, to.PrimaryColor, weight),
        Vector3.Lerp(from.SecondaryColor, to.SecondaryColor, weight),
        float.Lerp(from.ShadowStop, to.ShadowStop, weight),
        float.Lerp(from.Height, to.Height, weight),
        switched ? to.TextureId : from.TextureId,
        switched ? to.SideTextureId : from.SideTextureId);

    private static RainLook Mix(RainLook from, RainLook to, float weight) => new(
        float.Lerp(from.Raindrops, to.Raindrops, weight),
        float.Lerp(from.Intensity, to.Intensity, weight),
        float.Lerp(from.Weight, to.Weight, weight),
        float.Lerp(from.Scatter, to.Scatter, weight),
        float.Lerp(from.Size, to.Size, weight),
        Vector4.Lerp(from.Color, to.Color, weight));

    private static ParticleLook Mix(ParticleLook from, ParticleLook to, float weight, bool carriesTargetTexture)
    {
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
