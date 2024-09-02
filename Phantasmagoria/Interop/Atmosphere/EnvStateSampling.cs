using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Interop.Atmosphere;

internal static class EnvStateSampling
{
    public static EnvironmentSample Sample(in EnvState state) => new(
        new FogLook(state.Fog.Color, state.Fog.Distance, state.Fog.Thickness, state.Fog.FogOpacity),
        new AmbientLook(state.Lighting.AmbientColor, state.Lighting.AmbientSaturation),
        state.SkyTextureId);

    public static void Apply(ref EnvState state, EnvironmentSample sample)
    {
        state.Fog.Color = sample.Fog.Color;
        state.Fog.Distance = sample.Fog.Distance;
        state.Fog.Thickness = sample.Fog.Thickness;
        state.Fog.FogOpacity = sample.Fog.Opacity;
        state.Lighting.AmbientColor = sample.Ambient.Color;
        state.Lighting.AmbientSaturation = sample.Ambient.Saturation;
        state.SkyTextureId = sample.SkyTextureId;
    }
}
