using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Consent;

public enum SceneKind
{
    Environment,
    TimeAndWeather,
    Furnishings,
    Lights,
    Effects,
}

// What the player lets a troupe change for them. A kind that is not granted is never realised, whoever sends it.
public sealed record Grants(
    bool Environment = true,
    bool TimeAndWeather = true,
    bool Furnishings = true,
    bool Lights = true,
    bool Effects = true)
{
    public static readonly Grants Everything = new();

    public static readonly IReadOnlyList<SceneKind> Kinds = Enum.GetValues<SceneKind>();

    public bool Allows(SceneKind kind) => kind switch
    {
        SceneKind.Environment => Environment,
        SceneKind.TimeAndWeather => TimeAndWeather,
        SceneKind.Furnishings => Furnishings,
        SceneKind.Lights => Lights,
        SceneKind.Effects => Effects,
        _ => false,
    };

    public Grants With(SceneKind kind, bool allowed) => kind switch
    {
        SceneKind.Environment => this with { Environment = allowed },
        SceneKind.TimeAndWeather => this with { TimeAndWeather = allowed },
        SceneKind.Furnishings => this with { Furnishings = allowed },
        SceneKind.Lights => this with { Lights = allowed },
        SceneKind.Effects => this with { Effects = allowed },
        _ => this,
    };

    public Scene Admit(Scene scene)
    {
        if (this == Everything)
        {
            return scene;
        }

        var environment = scene.Environment;
        if (!TimeAndWeather)
        {
            environment = environment with { DayTimeSeconds = null, WeatherId = null };
        }

        if (!Environment)
        {
            environment = new() { DayTimeSeconds = environment.DayTimeSeconds, WeatherId = environment.WeatherId };
        }

        return scene with
        {
            Environment = environment,
            Reach = Environment ? scene.Reach : null,
            Furnishings = Furnishings ? scene.Furnishings : [],
            Lights = Lights ? scene.Lights : [],
            Effects = Effects ? scene.Effects : [],
        };
    }

    public IReadOnlyList<SceneKind> WithheldFrom(Scene scene) =>
        [.. Kinds.Where(kind => !Allows(kind) && Uses(scene, kind))];

    public static bool Uses(Scene scene, SceneKind kind) => kind switch
    {
        SceneKind.Environment => scene.Environment with { DayTimeSeconds = null, WeatherId = null } != Core.Environment.EnvironmentOverride.Nothing,
        SceneKind.TimeAndWeather => scene.Environment.DayTimeSeconds is not null || scene.Environment.WeatherId is not null,
        SceneKind.Furnishings => !scene.Furnishings.IsEmpty,
        SceneKind.Lights => !scene.Lights.IsEmpty,
        SceneKind.Effects => !scene.Effects.IsEmpty,
        _ => false,
    };
}
