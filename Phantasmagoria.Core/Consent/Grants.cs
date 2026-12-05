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
    Pictures,
    Flashing,
    Models,
    Text,
}

// What the player lets a troupe change for them. A kind that is not granted is never realised, whoever sends it.
// Flashing is the one kind withheld until the player asks for it: without it strobes hold steady and hard-edged
// chases and patterns fade instead of snapping. Without Blocking every furnishing can be walked through.
// Pictures and Models, what a venue's hosts uploaded themselves, also wait until the player turns them on. Without
// Pictures a light that would project one is still shown, plain or with its game pattern, a covered item stands plain
// and a model is shown unpainted. Without Models a group's own models are left out. Adult content from the workshop
// needs Adult as well, and is shown only to an account Lantern confirms as an adult, whatever this says. Without Text,
// the words hosts place as signs are left out.
public sealed record Grants(
    bool Environment = true,
    bool TimeAndWeather = true,
    bool Furnishings = true,
    bool Lights = true,
    bool Effects = true,
    bool Flashing = false,
    bool Blocking = true,
    bool Pictures = false,
    bool Adult = false,
    bool Models = false,
    bool Text = true)
{
    public static readonly Grants Everything = new();

    private static readonly Grants AllButFlashing = new(Pictures: true, Models: true);

    public static readonly IReadOnlyList<SceneKind> Kinds =
        [SceneKind.Environment, SceneKind.TimeAndWeather, SceneKind.Furnishings, SceneKind.Lights, SceneKind.Effects, SceneKind.Blocking, SceneKind.Pictures, SceneKind.Models, SceneKind.Text, SceneKind.Flashing];

    public bool Allows(SceneKind kind) => kind switch
    {
        SceneKind.Environment => Environment,
        SceneKind.TimeAndWeather => TimeAndWeather,
        SceneKind.Furnishings => Furnishings,
        SceneKind.Lights => Lights,
        SceneKind.Effects => Effects,
        SceneKind.Blocking => Blocking,
        SceneKind.Pictures => Pictures,
        SceneKind.Models => Models,
        SceneKind.Text => Text,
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
        SceneKind.Pictures => this with { Pictures = allowed },
        SceneKind.Models => this with { Models = allowed },
        SceneKind.Text => this with { Text = allowed },
        SceneKind.Flashing => this with { Flashing = allowed },
        _ => this,
    };

    public Scene Admit(Scene scene)
    {
        if (this with { Flashing = false, Pictures = true, Models = true, Adult = false } == AllButFlashing && (Pictures || !HasPictures(scene)) && (Models || !HasModels(scene)))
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
            Furnishings = !Furnishings ? [] : Unpostered(Blocking ? scene.Furnishings : Walkable(scene.Furnishings)),
            Lights = !Lights ? [] : Pictures ? scene.Lights : Unpictured(scene.Lights),
            Effects = Effects ? scene.Effects : [],
            Cues = this.CuesUnder(scene),
            Zones = !Environment ? Bare(scene.Zones) : TimeAndWeather ? scene.Zones : ZonesWithoutTimeOrWeather(scene.Zones),
        };
    }

    // Without leave for the environment a zone still marks out where its own content is shown, so it stays as a shape that changes nothing.
    private static readonly ConditionalWeakTable<ImmutableList<Zone>, ImmutableList<Zone>> Bared = [];

    private static ImmutableList<Zone> Bare(ImmutableList<Zone> zones) =>
        zones.Exists(zone => !zone.Look.IsEmpty)
            ? Bared.GetValue(zones, held => held.ConvertAll(zone => zone with { Look = EnvironmentOverride.Nothing }))
            : zones;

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

    private static readonly ConditionalWeakTable<ImmutableList<SceneFurnishing>, ImmutableList<SceneFurnishing>> BareOfPictures = [];
    private static readonly ConditionalWeakTable<ImmutableList<SceneFurnishing>, ImmutableList<SceneFurnishing>> BareOfModels = [];
    private static readonly ConditionalWeakTable<ImmutableList<SceneFurnishing>, ImmutableList<SceneFurnishing>> BareOfText = [];

    // Without leave for pictures, posters are not shown, covered housing items stand plain and models go unpainted;
    // without leave for models, the group's own models are not shown.
    private ImmutableList<SceneFurnishing> Unpostered(ImmutableList<SceneFurnishing> furnishings)
    {
        if (!Models && furnishings.Exists(item => item.Model.IsMade))
        {
            furnishings = BareOfModels.GetValue(furnishings, held => held.RemoveAll(item => item.Model.IsMade));
        }

        if (!Text && furnishings.Exists(item => item.Model.IsText))
        {
            furnishings = BareOfText.GetValue(furnishings, held => held.RemoveAll(item => item.Model.IsText));
        }

        return Pictures || !furnishings.Exists(IsPictured)
            ? furnishings
            : BareOfPictures.GetValue(furnishings, held => held.RemoveAll(item => item.Model.IsPoster)
                .ConvertAll(item => item.Model.IsCovered ? item with { Model = item.Model.Plain } : item.Model.IsMade ? item with { Model = item.Model with { Picture = null } } : item));
    }

    private static bool IsPictured(SceneFurnishing item) => item.Model.Picture is not null;

    private static bool HasPictures(Scene scene) =>
        scene.Lights.Exists(light => light.Picture is not null) || scene.Furnishings.Exists(IsPictured);

    private static bool HasModels(Scene scene) => scene.Furnishings.Exists(item => item.Model.IsMade);

    private static readonly ConditionalWeakTable<ImmutableList<SceneLight>, ImmutableList<SceneLight>> Plain = [];

    private static ImmutableList<SceneLight> Unpictured(ImmutableList<SceneLight> lights) =>
        lights.Exists(light => light.Picture is not null)
            ? Plain.GetValue(lights, held => held.ConvertAll(light => light.Picture is null ? light : light with { Picture = null }))
            : lights;

    public IReadOnlyList<SceneKind> WithheldFrom(Scene scene) =>
        [.. Kinds.Where(kind => !Allows(kind) && Uses(scene, kind))];

    public static bool Uses(Scene scene, SceneKind kind) => CueConsent.CuesUse(scene, kind) || kind switch
    {
        SceneKind.Environment => !(scene.Environment with { DayTimeSeconds = null, WeatherId = null }).IsEmpty
            || scene.Zones.Exists(zone => !zone.Look.IsEmpty),
        SceneKind.TimeAndWeather => scene.Environment.DayTimeSeconds is not null || scene.Environment.WeatherId is not null
            || scene.Zones.Exists(zone => zone.Look.DayTimeSeconds is not null || zone.Look.WeatherId is not null),
        SceneKind.Furnishings => !scene.Furnishings.IsEmpty,
        SceneKind.Lights => !scene.Lights.IsEmpty,
        SceneKind.Effects => !scene.Effects.IsEmpty,
        SceneKind.Blocking => scene.Furnishings.Exists(item => item.Collides),
        SceneKind.Pictures => HasPictures(scene),
        SceneKind.Models => HasModels(scene),
        SceneKind.Text => scene.Furnishings.Exists(item => item.Model.IsText),
        SceneKind.Flashing => scene.UsesFlashing(),
        _ => false,
    };
}
