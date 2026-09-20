namespace Phantasmagoria.Core.Environment;

public sealed record EnvironmentOverride(
    FogLook? Fog = null,
    AmbientLook? Ambient = null,
    uint? SkyTextureId = null,
    float? DayTimeSeconds = null,
    byte? WeatherId = null,
    SunLook? Sun = null,
    StarLook? Stars = null,
    CloudLook? Clouds = null,
    RainLook? Rain = null,
    ParticleLook? Particles = null,
    WindLook? Wind = null,
    GradeLook? Grade = null,
    WeatherEffectsLook? WeatherEffects = null,
    LookSource? Source = null)
{
    public static readonly EnvironmentOverride Nothing = new();

    public bool IsEmpty => this == Nothing;
}
