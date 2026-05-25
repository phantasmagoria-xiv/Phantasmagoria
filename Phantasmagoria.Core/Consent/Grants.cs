using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Consent;

public enum SceneKind
{
    Environment,
    TimeAndWeather,
    Furnishings,
    Lights,
    Effects,
    Blocking,
    Flashing,
}

// What the player lets a troupe change for them. A kind that is not granted is never realised, whoever sends it.
// Flashing is the one kind withheld until the player asks for it: without it strobes hold steady and hard-edged
// chases and patterns fade instead of snapping. Without Blocking every furnishing can be walked through.
public sealed record Grants(
    bool Environment = true,
    bool TimeAndWeather = true,
    bool Furnishings = true,
    bool Lights = true,
    bool Effects = true,
    bool Flashing = false,
    bool Blocking = true)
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
        SceneKind.Blocking => Blocking,
        SceneKind.Flashing => Flashing,
        _ => false,
    };

    public Grants With(SceneKind kind, bool allowed) => kind switch
    {
        SceneKind.Environment => this with { Environment = allowed },
        SceneKind.TimeAndWeather => this with { TimeAndWeather = allowed },
        SceneKind.Furnishings => this with { Furnishings = allowed },
        SceneKind.Lights => this with { Lights = allowed },
        SceneKind.Effects => this with { Effects = allowed },
        SceneKind.Blocking => this with { Blocking = allowed },
        SceneKind.Flashing => this with { Flashing = allowed },
        _ => this,
    };

    public Scene Admit(Scene scene)
    {
        if (this with { Flashing = false } == Everything)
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
            Furnishings = !Furnishings ? [] : Blocking ? scene.Furnishings : Walkable(scene.Furnishings),
            Lights = Lights ? scene.Lights : [],
            Effects = Effects ? scene.Effects : [],
            Cues = this.CuesUnder(scene),
            Zones = !Environment ? [] : TimeAndWeather ? scene.Zones : ZonesWithoutTimeOrWeather(scene.Zones),
        };
    }

    // A zone is environment, and its hour and weather go by their own grant. The thinned list is kept for as long as
    // the scene's own, so asking again every frame hands back the very same one.
    private static readonly ConditionalWeakTable<ImmutableList<Zone>, ImmutableList<Zone>> Thinned = [];

    private static ImmutableList<Zone> ZonesWithoutTimeOrWeather(ImmutableList<Zone> zones) =>
        zones.Exists(zone => zone.Look.DayTimeSeconds is not null || zone.Look.WeatherId is not null)
            ? Thinned.GetValue(zones, held => held.ConvertAll(zone => zone with { Look = zone.Look with { DayTimeSeconds = null, WeatherId = null } }))
            : zones;

    private static readonly ConditionalWeakTable<ImmutableList<SceneFurnishing>, ImmutableList<SceneFurnishing>> Unblocked = [];

    private static ImmutableList<SceneFurnishing> Walkable(ImmutableList<SceneFurnishing> furnishings) =>
        furnishings.Exists(item => item.Collides)
            ? Unblocked.GetValue(furnishings, held => held.ConvertAll(item => item.Collides ? item with { Collides = false } : item))
            : furnishings;

    public IReadOnlyList<SceneKind> WithheldFrom(Scene scene) =>
        [.. Kinds.Where(kind => !Allows(kind) && Uses(scene, kind))];

    public static bool Uses(Scene scene, SceneKind kind) => CueConsent.CuesUse(scene, kind) || kind switch
    {
        SceneKind.Environment => scene.Environment with { DayTimeSeconds = null, WeatherId = null } != Core.Environment.EnvironmentOverride.Nothing
            || scene.Zones.Exists(zone => !zone.Look.IsEmpty),
        SceneKind.TimeAndWeather => scene.Environment.DayTimeSeconds is not null || scene.Environment.WeatherId is not null
            || scene.Zones.Exists(zone => zone.Look.DayTimeSeconds is not null || zone.Look.WeatherId is not null),
        SceneKind.Furnishings => !scene.Furnishings.IsEmpty,
        SceneKind.Lights => !scene.Lights.IsEmpty,
        SceneKind.Effects => !scene.Effects.IsEmpty,
        SceneKind.Blocking => scene.Furnishings.Exists(item => item.Collides),
        SceneKind.Flashing => scene.UsesFlashing(),
        _ => false,
    };
}
