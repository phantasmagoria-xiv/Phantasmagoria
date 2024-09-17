using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public sealed record StarterLook(string Name, EnvironmentOverride Channels);

// Values measured in game: snow captured from Empyreum's own Snow, rain tuned by eye in a zone with no rain.
public static class StarterLooks
{
    private static readonly RainLook Rain = new(
        Raindrops: 1f,
        Intensity: 1f,
        Weight: 1f,
        Scatter: 0.3f,
        Size: 1f,
        Color: new Vector4(0.7f, 0.75f, 0.85f, 1f));

    private static readonly ParticleLook Snow = new(
        Intensity: 1f,
        Weight: 1.2f,
        Spread: 3f,
        Speed: 0.1f,
        Size: 7f,
        Color: new Vector4(0.915f, 0.974f, 1f, 1f),
        Glow: 0f,
        Spin: 0f,
        TextureId: 1);

    private static readonly EnvironmentOverride Overcast = new(
        Fog: new FogLook(new Vector4(0.26f, 0.315f, 0.396f, 0.915f), Distance: 0f, Thickness: 1.5f, Opacity: 0.23f),
        SkyTextureId: 30,
        Sun: new SunLook(new Vector3(0.806f, 0.885f, 0.962f), new Vector3(0.099f, 0.095f, 0.09f)),
        Clouds: new CloudLook(
            new Vector3(0.34f, 0.388f, 0.464f),
            new Vector3(0.34f, 0.388f, 0.464f),
            ShadowStop: 0.434f,
            Height: 0.883f,
            TextureId: 8,
            SideTextureId: 8),
        Wind: new WindLook(Direction: -MathF.PI, Angle: 0f, Speed: 3f));

    public static IReadOnlyList<StarterLook> All { get; } =
    [
        new("Rain only", new EnvironmentOverride(Rain: Rain)),
        new("Snow only", new EnvironmentOverride(Particles: Snow)),
        new("Overcast", Overcast),
        new("Rainstorm", Overcast with { Rain = Rain }),
        new("Snowfall", Overcast with { Particles = Snow }),
    ];
}
