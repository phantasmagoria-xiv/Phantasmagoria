using System.Numerics;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// One track played on its own over the tableau, asked of the cue evaluator itself, so a timeline's lane shows
// exactly what the stage would: the approach from where the target stands, the easings, and the hold at the end.
public sealed class TrackPreview
{
    private static readonly Guid ProbeCue = new("7f0c5d0e-58a1-4c0b-9a55-0f6f3c0e9b11");
    private static readonly LightLook ProbeLook = new(Vector3.One, Intensity: 1f, Range: 1f, FalloffFactor: 1f, ConeAngleDegrees: 45f);

    private readonly CueTarget target;
    private readonly Scene stage;
    private readonly CuePlan plan;
    private readonly RealEnvironment real;

    private TrackPreview(CueTarget target, Scene stage, CuePlan plan, RealEnvironment real) =>
        (this.target, this.stage, this.plan, this.real) = (target, stage, plan, real);

    // Nothing when the track's light, item, group, zone or effect is not on the stage: such a track is ignored when the cue plays.
    public static TrackPreview? Of(Scene scene, CueTrack track, RealEnvironment real = default)
    {
        var target = track.Target;
        Scene? stage = target.Kind switch
        {
            CueTargetKind.Environment => Scene.Empty with { Environment = scene.Environment },
            CueTargetKind.LightIntensity or CueTargetKind.LightColour =>
                scene.Lights.Find(light => light.Id == target.Item) is { } light ? Scene.Empty with { Lights = [light with { Group = null }] } : null,
            CueTargetKind.ItemShown => scene.Contains(target.Item) ? Scene.Empty with { Lights = [Probe(target.Item, null)] } : null,
            CueTargetKind.GroupShown => scene.Groups().Contains(target.Group!) ? Scene.Empty with { Lights = [Probe(ProbeCue, target.Group)] } : null,
            CueTargetKind.HouseLights => Scene.Empty with { Lights = [Probe(ProbeCue, null)] },
            CueTargetKind.FurnishingState =>
                scene.Furnishings.Find(furnishing => furnishing.Id == target.Item) is { } furnishing ? Scene.Empty with { Furnishings = [furnishing with { Group = null }] } : null,
            _ when target.IsOfAnEffect =>
                scene.Effects.Find(effect => effect.Id == target.Item) is { } effect ? Scene.Empty with { Effects = [effect with { Group = null }] } : null,
            _ when target.IsOfAZone =>
                scene.ZoneWith(target.Item) is { } zone ? Scene.Empty with { Environment = scene.Environment, Zones = [zone] } : null,
            _ => null,
        };
        if (stage is null)
        {
            return null;
        }

        var lastsMs = track.Keyframes.IsEmpty ? 0 : track.Keyframes.Max(keyframe => keyframe.AtMs);
        var cue = new Cue(ProbeCue, CueLimits.UnnamedLabel, lastsMs, [track]);
        return new TrackPreview(target, stage, CuePlan.For([cue], Performance.Nothing.Firing(ProbeCue, 0)), real);
    }

    // Nothing for a sky or weather the tableau leaves to the game, or a furnishing left as it stands, where the track has not yet chosen.
    public CueValue? At(int ms)
    {
        var shown = plan.Evaluate(stage, ms, real);
        return target.Kind switch
        {
            CueTargetKind.Environment => EnvironmentChannels.Read(shown.Environment, real, target.Channel),
            CueTargetKind.LightColour => CueValue.Colour(shown.Lights[0].Look.Color),
            CueTargetKind.ItemShown or CueTargetKind.GroupShown => CueValue.Shown(!shown.Lights.IsEmpty),
            CueTargetKind.EffectTint => CueValue.Colour(shown.Effects[0].Drawn.Colour),
            CueTargetKind.EffectFire => CueValue.Shown(true),
            CueTargetKind.FurnishingState => shown.Furnishings[0].State is { } held ? CueValue.InState(held.Index) : null,
            CueTargetKind.ZoneEnvironment or CueTargetKind.ZoneStrength or CueTargetKind.ZoneCentre or CueTargetKind.ZoneExtent =>
                CueEvaluator.BaseValue(shown, target, real),
            _ => CueValue.Number(shown.Lights[0].Look.Intensity),
        };
    }

    private static SceneLight Probe(Guid id, string? group) => new(id, LightShape.Point, ProbeLook, Vector3.Zero, Group: group);
}
