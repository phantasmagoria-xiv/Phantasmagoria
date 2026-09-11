using System.Collections.Immutable;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Consent;

// A cue may change only the kinds the player grants: a track for anything else is taken out before the cue is played.
public static class CueConsent
{
    // Nothing for a group, or an item the scene does not hold: showing or hiding reaches only what is there.
    public static SceneKind? KindOf(CueTarget target, Scene scene) => target.Kind switch
    {
        CueTargetKind.Environment or CueTargetKind.ZoneEnvironment =>
            EnvironmentChannels.IsTimeOrWeather(target.Channel) ? SceneKind.TimeAndWeather : SceneKind.Environment,
        CueTargetKind.ZoneStrength or CueTargetKind.ZoneCentre or CueTargetKind.ZoneExtent => SceneKind.Environment,
        CueTargetKind.LightIntensity or CueTargetKind.LightColour or CueTargetKind.HouseLights => SceneKind.Lights,
        CueTargetKind.FurnishingState => SceneKind.Furnishings,
        CueTargetKind.EffectTint or CueTargetKind.EffectFire => SceneKind.Effects,
        CueTargetKind.ItemShown when scene.Furnishings.Any(item => item.Id == target.Item) => SceneKind.Furnishings,
        CueTargetKind.ItemShown when scene.Lights.Any(item => item.Id == target.Item) => SceneKind.Lights,
        CueTargetKind.ItemShown when scene.Effects.Any(item => item.Id == target.Item) => SceneKind.Effects,
        _ => null,
    };

    public static ImmutableList<Cue> CuesUnder(this Grants grants, Scene scene)
    {
        bool IsWithheld(CueTrack track) => KindOf(track.Target, scene) is { } kind && !grants.Allows(kind);

        return scene.Cues.Exists(cue => cue.Tracks.Exists(IsWithheld))
            ? scene.Cues.ConvertAll(cue => cue.Tracks.Exists(IsWithheld) ? cue with { Tracks = cue.Tracks.RemoveAll(IsWithheld) } : cue)
            : scene.Cues;
    }

    public static bool CuesUse(Scene scene, SceneKind kind) =>
        kind is SceneKind.Environment or SceneKind.TimeAndWeather
        && scene.Cues.Exists(cue => cue.Tracks.Exists(track => KindOf(track.Target, scene) == kind));
}
