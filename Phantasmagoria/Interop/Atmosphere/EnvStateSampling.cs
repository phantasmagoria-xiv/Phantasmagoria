using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Interop.Atmosphere;

internal static class EnvStateSampling
{
    public static EnvironmentSample Sample(in EnvState state) => new(
        new FogLook(state.Fog.Color, state.Fog.Distance, state.Fog.Thickness, state.Fog.FogOpacity),
        new AmbientLook(state.Lighting.AmbientColor, state.Lighting.AmbientSaturation),
        state.SkyTextureId,
        new SunLook(state.Lighting.SunlightColor, state.Lighting.MoonlightColor),
        new StarLook(
            state.Stars.ConstellationIntensity,
            state.Stars.ConstellationCount,
            state.Stars.StarCount,
            state.Stars.GalaxyIntensity,
            state.Stars.StarIntensity,
            state.Stars.MoonColor,
            state.Stars.MoonBrightness),
        new CloudLook(
            state.Clouds.PrimaryColor,
            state.Clouds.SecondaryColor,
            state.Clouds.ShadowStop,
            state.Clouds.Height,
            state.Clouds.TextureId,
            state.Clouds.SideTextureId),
        new RainLook(
            state.Rain.Raindrops,
            state.Rain.Intensity,
            state.Rain.Weight,
            state.Rain.Scatter,
            state.Rain.Size,
            state.Rain.Color),
        new ParticleLook(
            state.Particles.Intensity,
            state.Particles.Weight,
            state.Particles.Spread,
            state.Particles.Speed,
            state.Particles.Size,
            state.Particles.Color,
            state.Particles.Glow,
            state.Particles.Spin,
            state.Particles.TextureId),
        new WindLook(state.Wind.Direction, state.Wind.Angle, state.Wind.Speed));

    public static void Apply(ref EnvState state, EnvironmentSample sample)
    {
        state.SkyTextureId = sample.SkyTextureId;

        state.Fog.Color = sample.Fog.Color;
        state.Fog.Distance = sample.Fog.Distance;
        state.Fog.Thickness = sample.Fog.Thickness;
        state.Fog.FogOpacity = sample.Fog.Opacity;

        state.Lighting.AmbientColor = sample.Ambient.Color;
        state.Lighting.AmbientSaturation = sample.Ambient.Saturation;
        state.Lighting.SunlightColor = sample.Sun.SunlightColor;
        state.Lighting.MoonlightColor = sample.Sun.MoonlightColor;

        state.Stars.ConstellationIntensity = sample.Stars.ConstellationIntensity;
        state.Stars.ConstellationCount = sample.Stars.ConstellationCount;
        state.Stars.StarCount = sample.Stars.StarCount;
        state.Stars.GalaxyIntensity = sample.Stars.GalaxyIntensity;
        state.Stars.StarIntensity = sample.Stars.StarIntensity;
        state.Stars.MoonColor = sample.Stars.MoonColor;
        state.Stars.MoonBrightness = sample.Stars.MoonBrightness;

        state.Clouds.PrimaryColor = sample.Clouds.PrimaryColor;
        state.Clouds.SecondaryColor = sample.Clouds.SecondaryColor;
        state.Clouds.ShadowStop = sample.Clouds.ShadowStop;
        state.Clouds.Height = sample.Clouds.Height;
        state.Clouds.TextureId = sample.Clouds.TextureId;
        state.Clouds.SideTextureId = sample.Clouds.SideTextureId;

        state.Rain.Raindrops = sample.Rain.Raindrops;
        state.Rain.Intensity = sample.Rain.Intensity;
        state.Rain.Weight = sample.Rain.Weight;
        state.Rain.Scatter = sample.Rain.Scatter;
        state.Rain.Size = sample.Rain.Size;
        state.Rain.Color = sample.Rain.Color;

        state.Particles.Intensity = sample.Particles.Intensity;
        state.Particles.Weight = sample.Particles.Weight;
        state.Particles.Spread = sample.Particles.Spread;
        state.Particles.Speed = sample.Particles.Speed;
        state.Particles.Size = sample.Particles.Size;
        state.Particles.Color = sample.Particles.Color;
        state.Particles.Glow = sample.Particles.Glow;
        state.Particles.Spin = sample.Particles.Spin;
        state.Particles.TextureId = sample.Particles.TextureId;

        state.Wind.Direction = sample.Wind.Direction;
        state.Wind.Angle = sample.Wind.Angle;
        state.Wind.Speed = sample.Wind.Speed;
    }
}
