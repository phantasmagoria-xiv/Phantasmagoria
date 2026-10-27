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

    // Where a look came from changes nothing about it, so a source alone is no look.
    public bool IsEmpty => this == Nothing || (Source is not null && this with { Source = null } == Nothing);

    // The weather effects and where the look came from as Lantern would accept them, the same look when they already are.
    public EnvironmentOverride WithWeatherEffectsTidied()
    {
        var (effects, source) = (WeatherEffects?.Tidied(), Source?.Tidied());
        return ReferenceEquals(effects, WeatherEffects) && ReferenceEquals(source, Source) ? this : this with { WeatherEffects = effects, Source = source };
    }
}
