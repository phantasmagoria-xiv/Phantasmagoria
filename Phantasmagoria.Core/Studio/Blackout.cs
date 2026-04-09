using Phantasmagoria.Core.Cues;

namespace Phantasmagoria.Core.Studio;

// The cue behind the cue pad's blackout button: the house lights taken down to nothing, and held there.
public static class Blackout
{
    public const string Label = "Blackout";
    public const int UsualFadeMs = 1000;

    // A stage's own blackout cue, when it has one: hosts may retime it, and it is still found.
    public static Cue? In(IReadOnlyList<Cue> cues) => cues.FirstOrDefault(cue =>
        cue.Label == Label && cue.TrackFor(CueTarget.HouseLights) is { Keyframes: [.., var last] } && last.Value.AsNumber <= 0f);

    public static Cue New(Guid id, int fadeMs = UsualFadeMs) =>
        new Cue(id, Label, fadeMs, [new CueTrack(CueTarget.HouseLights, [new Keyframe(fadeMs, CueValue.Number(0f), Easing.EaseInOut)])]).Tidied();
}
