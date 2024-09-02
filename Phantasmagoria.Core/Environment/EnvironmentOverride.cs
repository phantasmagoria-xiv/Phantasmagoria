namespace Phantasmagoria.Core.Environment;

public sealed record EnvironmentOverride(
    FogLook? Fog = null,
    AmbientLook? Ambient = null,
    uint? SkyTextureId = null,
    float? DayTimeSeconds = null,
    byte? WeatherId = null)
{
    public static readonly EnvironmentOverride Nothing = new();

    public bool IsEmpty => this == Nothing;
}
