using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Cues;

// The scene to show: the tableau with what is being performed laid over it.
//
// Each play speaks for the targets its cue has tracks for, from the moment it starts. Plays are laid on in the
// order they were fired, so of two that touch one target the later is seen. A track approaches its first keyframe
// from wherever the target stood when the play started, runs through its keyframes, and then holds the last for
// as long as the play is remembered. A play that is released fades back to whatever lies beneath it.
// Skies, weathers, textures and visibility do not blend: they change at the keyframe, and at half of a release.
// A furnishing's state does the same, and a furnishing no cue holds is left as the game made it.
// A zone is changed where the scene lists it, and each player's plugin then lays it on by where that player stands.
// An effect's tint blends like a light's colour. Each fire keyframe a play has passed while it held the stage is one shot,
// and an effect's shots are added up over every play, so the count follows from the clock alone and every guest agrees.
public static class CueEvaluator
{
    public static Scene Evaluate(Scene scene, Performance performance, long timeMs, RealEnvironment real = default) =>
        CuePlan.For(scene.Cues, performance).Evaluate(scene, timeMs, real);

    // Where a target stands in the tableau itself, before any cue has touched it.
    public static CueValue? BaseValue(Scene scene, CueTarget target, RealEnvironment real = default) => target.Kind switch
    {
        CueTargetKind.Environment => EnvironmentChannels.Read(scene.Environment, real, target.Channel),
        CueTargetKind.LightIntensity => scene.Lights.Find(light => light.Id == target.Item) is { } light ? CueValue.Number(light.Look.Intensity) : null,
        CueTargetKind.LightColour => scene.Lights.Find(light => light.Id == target.Item) is { } light ? CueValue.Colour(light.Look.Color) : null,
        CueTargetKind.ItemShown => scene.Contains(target.Item) ? CueValue.Shown(true) : null,
        CueTargetKind.GroupShown => scene.Groups().Contains(target.Group!) ? CueValue.Shown(true) : null,
        CueTargetKind.HouseLights => CueValue.Number(1f),
        CueTargetKind.ZoneEnvironment => scene.ZoneWith(target.Item) is { } zone
            ? EnvironmentChannels.Read(zone.Look, BeneathTheZones(scene, real), target.Channel)
            : null,
        CueTargetKind.ZoneStrength => scene.ZoneWith(target.Item) is { } zone ? CueValue.Number(zone.Strength) : null,
        CueTargetKind.ZoneCentre => scene.ZoneWith(target.Item) is { } zone ? CueValue.Point(zone.Centre) : null,
        CueTargetKind.ZoneExtent => scene.ZoneWith(target.Item) is { } zone ? CueValue.Point(zone.Extent) : null,
        CueTargetKind.EffectTint => scene.Effects.Find(effect => effect.Id == target.Item) is { } effect ? CueValue.Colour(effect.Drawn.Colour) : null,
        CueTargetKind.EffectFire => scene.Effects.Exists(effect => effect.Id == target.Item) ? CueValue.Shown(true) : null,
        _ => null,
    };

    // What a zone is laid over where it sets nothing of its own: the scene's environment over the game's.
    public static RealEnvironment BeneathTheZones(Scene scene, RealEnvironment real) => scene.Environment.IsEmpty
        ? real
        : new RealEnvironment(EnvironmentBlend.Toward(real.Look, scene.Environment, 1f, switched: true), scene.Environment.DayTimeSeconds ?? real.DayTimeSeconds);

    public static float Eased(Easing easing, float progress)
    {
        var along = Math.Clamp(progress, 0f, 1f);
        return easing switch
        {
            Easing.EaseIn => along * along,
            Easing.EaseOut => 1f - (1f - along) * (1f - along),
            Easing.EaseInOut => along * along * (3f - 2f * along),
            Easing.Step => along >= 1f ? 1f : 0f,
            _ => along,
        };
    }
}

// The plays that speak for each target, worked out once for a set of cues and a performance and used every frame.
public sealed class CuePlan : IPerformedLook
{
    private const int MostTurnsKeptOnTheStack = 64;

    private readonly record struct Turn(Play Play, CueTrack Track)
    {
        public int FirstKeyframeAtMs => Track.Keyframes[0].AtMs;
    }

    private sealed record Showing(Play Play, Dictionary<Guid, CueTrack> Items, Dictionary<string, CueTrack> Groups);

    private readonly Dictionary<CueTarget, Turn[]> turns = [];
    private readonly Dictionary<Guid, CueTarget[]> zoneTargets = [];
    private readonly List<Showing> showings = [];
    private readonly bool touchesLights;
    private readonly bool touchesStates;
    private readonly bool touchesEffects;

    private CuePlan(ImmutableList<Cue> cues, Performance performance)
    {
        Cues = cues;
        Performance = performance;
        if (cues.IsEmpty || performance.IsEmpty)
        {
            return;
        }

        var spoken = new Dictionary<CueTarget, List<Turn>>();
        foreach (var play in performance.Plays)
        {
            if (cues.Find(cue => cue.Id == play.CueId)?.Tidied() is not { } cue)
            {
                continue;
            }

            var showing = new Showing(play, [], []);
            foreach (var track in cue.Tracks.Where(track => !track.Keyframes.IsEmpty))
            {
                switch (track.Target.Kind)
                {
                    case CueTargetKind.ItemShown:
                        showing.Items.TryAdd(track.Target.Item, track);
                        break;
                    case CueTargetKind.GroupShown:
                        showing.Groups.TryAdd(track.Target.Group ?? string.Empty, track);
                        break;
                    default:
                        if (!spoken.TryGetValue(track.Target, out var said))
                        {
                            spoken[track.Target] = said = [];
                        }

                        said.Add(new Turn(play, track));
                        break;
                }
            }

            if (showing.Items.Count + showing.Groups.Count > 0)
            {
                showings.Add(showing);
            }
        }

        foreach (var (target, said) in spoken)
        {
            turns[target] = [.. said];
        }

        touchesLights = turns.Keys.Any(target => target.Kind is CueTargetKind.LightIntensity or CueTargetKind.LightColour or CueTargetKind.HouseLights);
        touchesStates = turns.Keys.Any(target => target.Kind == CueTargetKind.FurnishingState);
        touchesEffects = turns.Keys.Any(target => target.IsOfAnEffect);
        Fires = turns.Keys.Any(target => target.Kind == CueTargetKind.EffectFire);
        foreach (var zoned in turns.Keys.Where(target => target.IsOfAZone).GroupBy(target => target.Item))
        {
            zoneTargets[zoned.Key] = [.. zoned];
        }

        PerformsTheEnvironment = turns.Keys.Any(target => target.Kind == CueTargetKind.Environment);
    }

    public ImmutableList<Cue> Cues { get; }

    public Performance Performance { get; }

    public bool ChangesNothing => turns.Count == 0 && showings.Count == 0;

    public bool PerformsTheEnvironment { get; private init; }

    public bool Fires { get; private init; }

    public static CuePlan For(ImmutableList<Cue> cues, Performance performance) => new(cues, performance);

    public Scene Evaluate(Scene scene, long timeMs, RealEnvironment real = default)
    {
        if (ChangesNothing)
        {
            return scene;
        }

        var environment = scene.Environment;
        foreach (var (target, said) in turns)
        {
            if (target.Kind == CueTargetKind.Environment
                && Standing(target, said, EnvironmentChannels.Read(scene.Environment, real, target.Channel), timeMs) is { } value)
            {
                environment = EnvironmentChannels.Write(environment, real, target.Channel, value);
            }
        }

        var zones = zoneTargets.Count > 0 ? Zoned(scene, timeMs, real) : scene.Zones;
        var lights = touchesLights ? Lit(scene.Lights, timeMs) : scene.Lights;
        var furnishings = touchesStates ? Posed(scene.Furnishings, timeMs) : scene.Furnishings;
        var effects = touchesEffects ? Effected(scene.Effects, timeMs) : scene.Effects;
        if (showings.Count > 0)
        {
            furnishings = Kept(furnishings, item => IsShown(item.Id, item.Group, timeMs));
            lights = Kept(lights, item => IsShown(item.Id, item.Group, timeMs));
            effects = Kept(effects, item => IsShown(item.Id, item.Group, timeMs));
        }

        var unchanged = environment == scene.Environment
            && ReferenceEquals(lights, scene.Lights)
            && ReferenceEquals(furnishings, scene.Furnishings)
            && ReferenceEquals(effects, scene.Effects)
            && ReferenceEquals(zones, scene.Zones);
        return unchanged ? scene : scene with { Environment = environment, Lights = lights, Furnishings = furnishings, Effects = effects, Zones = zones };
    }

    // The environment tracks alone, laid over a look already staged for one player. Nothing is made on the way,
    // so it can be asked every frame for a player who is walking through zones.
    public StagedLook Over(StagedLook beneath, long timeMs)
    {
        if (!PerformsTheEnvironment)
        {
            return beneath;
        }

        var standing = new RealEnvironment(beneath.Look, beneath.DayTimeSeconds);
        var staged = beneath;
        foreach (var (target, said) in turns)
        {
            if (target.Kind == CueTargetKind.Environment
                && Standing(target, said, EnvironmentChannels.Read(EnvironmentOverride.Nothing, standing, target.Channel), timeMs) is { } value)
            {
                staged = StagedChannels.Write(staged, target.Channel, value);
            }
        }

        return staged;
    }

    // Each play that fires an effect, with how many of its shots have gone off by this moment.
    public IEnumerable<(Guid Effect, Play Play, int Shots)> ShotsAt(long timeMs)
    {
        foreach (var (target, said) in turns)
        {
            if (target.Kind != CueTargetKind.EffectFire)
            {
                continue;
            }

            foreach (var turn in said)
            {
                yield return (target.Item, turn.Play, Shots(turn, timeMs));
            }
        }
    }

    // Whether anything is still on its way at this moment. Once nothing is, the performed look stays as it is.
    public bool IsInMotionAt(long timeMs)
    {
        foreach (var play in Performance.Plays)
        {
            if (Cues.Find(cue => cue.Id == play.CueId) is not { } cue)
            {
                continue;
            }

            var isReleasing = play.ReleasedAtMs is { } released && timeMs < released + play.ReleaseMs;
            if (isReleasing || (play.ReleasedAtMs is null && timeMs < play.StartedAtMs + cue.DurationMs))
            {
                return true;
            }
        }

        return false;
    }

    private ImmutableList<SceneLight> Lit(ImmutableList<SceneLight> lights, long timeMs)
    {
        var house = turns.TryGetValue(CueTarget.HouseLights, out var dimming)
            ? Math.Clamp(Blended(dimming, CueValue.Number(1f), timeMs, wraps: false).AsNumber, 0f, 1f)
            : 1f;

        var lit = lights;
        for (var index = 0; index < lights.Count; index++)
        {
            var light = lights[index];
            var look = light.Look;
            if (turns.TryGetValue(CueTarget.IntensityOf(light.Id), out var brightening))
            {
                var intensity = Blended(brightening, CueValue.Number(look.Intensity), timeMs, wraps: false).AsNumber;
                look = look with { Intensity = Math.Clamp(intensity, 0f, CueLimits.BrightestLight) };
            }

            if (turns.TryGetValue(CueTarget.ColourOf(light.Id), out var colouring))
            {
                look = look with { Color = Blended(colouring, CueValue.Colour(look.Color), timeMs, wraps: false).AsOpaqueColour };
            }

            look = look with { Intensity = look.Intensity * house };
            if (look != light.Look)
            {
                lit = lit.SetItem(index, light with { Look = look });
            }
        }

        return lit;
    }

    // A zone's own look starts from what it sets, and where it sets nothing, from what it is laid over.
    private ImmutableList<Zone> Zoned(Scene scene, long timeMs, RealEnvironment real)
    {
        var zones = scene.Zones;
        RealEnvironment? beneath = null;
        for (var index = 0; index < scene.Zones.Count; index++)
        {
            var zone = scene.Zones[index];
            if (!zoneTargets.TryGetValue(zone.Id, out var targets))
            {
                continue;
            }

            var held = zone;
            foreach (var target in targets)
            {
                var said = turns[target];
                switch (target.Kind)
                {
                    case CueTargetKind.ZoneEnvironment:
                        beneath ??= CueEvaluator.BeneathTheZones(scene, real);
                        if (Standing(target, said, EnvironmentChannels.Read(zone.Look, beneath.Value, target.Channel), timeMs) is { } value)
                        {
                            held = held with { Look = EnvironmentChannels.Write(held.Look, beneath.Value, target.Channel, value) };
                        }

                        break;
                    case CueTargetKind.ZoneStrength:
                        held = held with { Strength = Blended(said, CueValue.Number(zone.Strength), timeMs, wraps: false).AsNumber };
                        break;
                    case CueTargetKind.ZoneCentre:
                        held = held with { Centre = Blended(said, CueValue.Point(zone.Centre), timeMs, wraps: false).AsPoint };
                        break;
                    case CueTargetKind.ZoneExtent:
                        held = held with { Extent = Blended(said, CueValue.Point(zone.Extent), timeMs, wraps: false).AsPoint };
                        break;
                }
            }

            if (held.WithinLimits() is { } sound && sound != zone)
            {
                zones = zones.SetItem(index, sound);
            }
        }

        return zones;
    }

    private ImmutableList<SceneEffect> Effected(ImmutableList<SceneEffect> effects, long timeMs)
    {
        var effected = effects;
        for (var index = 0; index < effects.Count; index++)
        {
            var effect = effects[index];
            var changed = effect;
            if (turns.TryGetValue(CueTarget.TintOf(effect.Id), out var tinting))
            {
                var colour = Blended(tinting, CueValue.Colour(effect.Drawn.Colour), timeMs, wraps: false).Amount;
                var look = (effect.Drawn with { Tint = new Vector3(colour.X, colour.Y, colour.Z), Opacity = colour.W }).Clamped();
                changed = look == effect.Drawn ? changed : changed with { Look = look };
            }

            if (turns.TryGetValue(CueTarget.Firing(effect.Id), out var firing))
            {
                var shots = 0;
                foreach (var turn in firing)
                {
                    shots += Shots(turn, timeMs);
                }

                changed = changed with { Shots = effect.Shots + shots };
            }

            if (changed != effect)
            {
                effected = effected.SetItem(index, changed);
            }
        }

        return effected;
    }

    // A shot fired before the play gave way counts for good. One due after it never fires.
    private static int Shots(Turn turn, long timeMs)
    {
        var start = turn.Play.StartedAtMs;
        var until = Math.Min(timeMs, (turn.Play.GivesWayAtMs() ?? long.MaxValue) - 1);
        var shots = 0;
        foreach (var keyframe in turn.Track.Keyframes)
        {
            if (start + keyframe.AtMs > until)
            {
                break;
            }

            shots += keyframe.Value.IsShown ? 1 : 0;
        }

        return shots;
    }

    // Only so many furnishings are held in a state at once: the first in the scene's order, the same for everyone.
    private ImmutableList<SceneFurnishing> Posed(ImmutableList<SceneFurnishing> furnishings, long timeMs)
    {
        var posed = furnishings;
        var held = 0;
        for (var index = 0; index < furnishings.Count && held < CueLimits.FurnishingsHeldInAState; index++)
        {
            var furnishing = furnishings[index];
            if (turns.TryGetValue(CueTarget.StateOf(furnishing.Id), out var said) && Held(said, timeMs) is { } state)
            {
                held++;
                posed = posed.SetItem(index, furnishing with { State = state });
            }
        }

        return posed;
    }

    // The latest play in effect holds the furnishing, from its keyframe or from when a later play let go of it.
    private static HeldState? Held(Turn[] said, long timeMs)
    {
        var sinceALaterPlayLetGo = long.MinValue;
        for (var index = said.Length - 1; index >= 0; index--)
        {
            var turn = said[index];
            if (LatestKeyframe(turn, timeMs) is { } keyframe)
            {
                return new HeldState(keyframe.Value.AsState, Math.Max(turn.Play.StartedAtMs + keyframe.AtMs, sinceALaterPlayLetGo));
            }

            if (turn.Play.GivesWayAtMs() is { } gaveWay && gaveWay <= timeMs)
            {
                sinceALaterPlayLetGo = Math.Max(sinceALaterPlayLetGo, gaveWay);
            }
        }

        return null;
    }

    // Of the plays that speak for an item, by its own track or else its group's, the latest in effect is heard.
    private bool IsShown(Guid id, string? group, long timeMs)
    {
        for (var index = showings.Count - 1; index >= 0; index--)
        {
            var showing = showings[index];
            var track = showing.Items.GetValueOrDefault(id) ?? (group is null ? null : showing.Groups.GetValueOrDefault(group));
            if (track is not null && Switched(new Turn(showing.Play, track), timeMs) is { } value)
            {
                return value.IsShown;
            }
        }

        return true;
    }

    private static ImmutableList<T> Kept<T>(ImmutableList<T> items, Predicate<T> isShown) => items.RemoveAll(item => !isShown(item));

    private static CueValue? Standing(CueTarget target, Turn[] said, CueValue? beneath, long timeMs)
    {
        if (target.Switches)
        {
            for (var index = said.Length - 1; index >= 0; index--)
            {
                if (Switched(said[index], timeMs) is { } chosen)
                {
                    return chosen;
                }
            }

            return null;
        }

        return beneath is { } resting ? Blended(said, resting, timeMs, wraps: target.Channel == EnvironmentChannel.DayTime) : null;
    }

    private static CueValue? Switched(Turn turn, long timeMs) => LatestKeyframe(turn, timeMs)?.Value;

    private static Keyframe? LatestKeyframe(Turn turn, long timeMs)
    {
        var elapsed = timeMs - turn.Play.StartedAtMs;
        if (elapsed < turn.FirstKeyframeAtMs || turn.Play.WeightAt(timeMs) < 0.5f)
        {
            return null;
        }

        var keyframes = turn.Track.Keyframes;
        var latest = keyframes.Count - 1;
        while (keyframes[latest].AtMs > elapsed)
        {
            latest--;
        }

        return keyframes[latest];
    }

    private static CueValue Blended(Turn[] said, CueValue beneath, long timeMs, bool wraps)
    {
        Span<CueValue> startedFrom = said.Length <= MostTurnsKeptOnTheStack ? stackalloc CueValue[said.Length] : new CueValue[said.Length];
        Span<bool> known = said.Length <= MostTurnsKeptOnTheStack ? stackalloc bool[said.Length] : new bool[said.Length];
        known.Clear();
        return Through(said, startedFrom, known, beneath, timeMs, wraps);
    }

    private static CueValue Through(ReadOnlySpan<Turn> said, Span<CueValue> startedFrom, Span<bool> known, CueValue beneath, long timeMs, bool wraps)
    {
        var first = 0;
        for (var index = said.Length - 1; index > 0; index--)
        {
            if (timeMs - said[index].Play.StartedAtMs >= said[index].FirstKeyframeAtMs && said[index].Play.WeightAt(timeMs) >= 1f)
            {
                first = index;
                break;
            }
        }

        var value = beneath;
        for (var index = first; index < said.Length; index++)
        {
            var turn = said[index];
            var elapsed = timeMs - turn.Play.StartedAtMs;
            var weight = turn.Play.WeightAt(timeMs);
            if (elapsed < 0 || weight <= 0f)
            {
                continue;
            }

            CueValue spoken;
            if (elapsed < turn.FirstKeyframeAtMs)
            {
                if (!known[index])
                {
                    startedFrom[index] = Through(said[..index], startedFrom, known, beneath, turn.Play.StartedAtMs, wraps);
                    known[index] = true;
                }

                var opening = turn.Track.Keyframes[0];
                spoken = Mixed(startedFrom[index], opening.Value, CueEvaluator.Eased(opening.Easing, elapsed / (float)opening.AtMs), wraps);
            }
            else
            {
                spoken = Along(turn.Track.Keyframes, elapsed, wraps);
            }

            value = weight >= 1f ? spoken : Mixed(value, spoken, weight, wraps);
        }

        return value;
    }

    private static CueValue Along(ImmutableList<Keyframe> keyframes, long elapsed, bool wraps)
    {
        var next = keyframes.Count - 1;
        if (elapsed >= keyframes[next].AtMs)
        {
            return keyframes[next].Value;
        }

        while (keyframes[next - 1].AtMs > elapsed)
        {
            next--;
        }

        var (from, to) = (keyframes[next - 1], keyframes[next]);
        var progress = (elapsed - from.AtMs) / (float)(to.AtMs - from.AtMs);
        return Mixed(from.Value, to.Value, CueEvaluator.Eased(to.Easing, progress), wraps);
    }

    // The time of day goes the short way round the clock.
    private static CueValue Mixed(CueValue from, CueValue to, float weight, bool wraps) => wraps
        ? CueValue.Number(TimeOfDay.Blend(from.AsNumber, to.AsNumber, weight))
        : new CueValue(Vector4.Lerp(from.Amount, to.Amount, weight));
}
