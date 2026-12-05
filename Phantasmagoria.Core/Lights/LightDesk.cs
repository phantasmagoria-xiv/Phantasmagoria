using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lights;

// Everything that decides how the lights look this frame, in order: the scene's own animation and motion,
// whatever is laid over them (cue tracks, the house lights), how present the dressing is, and last the flash limiter.
// Nothing reaches the game except through here.
public sealed class LightDesk
{
    private readonly FlashLimiter limiter = new();
    private LightChoreography choreography = LightChoreography.Empty;

    // Given the animated lights, answers with the lights as they should be shown. It may change looks and places,
    // and may leave lights out. The limiter sees whatever it answers.
    public Func<IReadOnlyList<LightFrame>, IReadOnlyList<LightFrame>>? Overlay { get; set; }

    public FlashReport Limiter => limiter.Report;

    // The answer holds a frame for each light given, in order, then any light lately removed that is still fading out.
    // A light of a zone is as present as that zone's content is, on top of the dressing's own presence.
    public IReadOnlyList<LightFrame> Frame(
        IReadOnlyList<SceneLight> lights,
        Tempo? tempo,
        double seconds,
        float presence,
        TimeSpan elapsed,
        bool flashingGranted,
        FlashLimit limit,
        Func<Guid, float>? presenceOf = null)
    {
        if (!ReferenceEquals(lights, choreography.Lights))
        {
            choreography = choreography.Following(lights);
        }

        IReadOnlyList<LightFrame> frames = choreography.At(tempo, seconds, flashingGranted);
        frames = Overlay?.Invoke(frames) ?? frames;
        if (presence != 1f || presenceOf is not null)
        {
            static float Clamped(float share) => float.IsFinite(share) ? Math.Clamp(share, 0f, 1f) : 0f;
            var present = Clamped(presence);
            frames = [.. frames.Select(frame => frame with { Look = frame.Look with { Intensity = frame.Look.Intensity * present * Clamped(presenceOf?.Invoke(frame.Id) ?? 1f) } })];
        }

        return limiter.Admit(frames, elapsed, flashingGranted, limit);
    }

    public void Blackout() => limiter.Blackout();
}
