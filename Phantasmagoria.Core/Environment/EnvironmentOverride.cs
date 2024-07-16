namespace Phantasmagoria.Core.Environment;

public sealed record EnvironmentOverride(FogLook? Fog = null, AmbientLook? Ambient = null)
{
    public static readonly EnvironmentOverride Nothing = new();

    public bool IsEmpty => Fog is null && Ambient is null;
}
