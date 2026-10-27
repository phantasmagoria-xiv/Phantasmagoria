using System.Numerics;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Net;

// The beat, the light animators and the motions of the stage the player stands on: what a tempo bar, an animator
// panel and a safety readout work through. Every change is an edit to the tableau like any other and can be undone.
internal sealed class ClubKit(SceneRealiser realiser, TableauSharing sharing, ConsentGate consent, ShowTime show, LightStage lights, EffectStage effects)
{
    private static readonly string TapGesture = Gesture.AcrossActions("tap tempo");

    private readonly TapTempo taps = new();

    public Tempo? Tempo => realiser.Editor.Current.Tempo;

    // Whether the beat is counted on Lantern's clock, and so falls at the same moment for everyone, or on this computer's.
    public bool BeatIsShared => show.IsShared;

    public long NowMs => show.NowMs;

    public double Seconds => show.Seconds;

    public BeatPhase? Phase => Tempo?.PhaseAt(show.Seconds);

    public double? Beats => Tempo?.BeatsAt(show.Seconds);

    public int Taps => taps.Taps;

    public string? WhyNotEdit =>
        realiser.Stage is null ? "You're not in a house, so there's no scene to set a tempo for."
        : sharing.IsClosedHere ? "Only the venue's hosts can change its tempo and animations."
        : null;

    public bool CanEdit => WhyNotEdit is null;

    // Where an edit is explained, and whether it is bad news. The studio sets it to its status line.
    public Action<string, bool> Say { get; set; } = (_, _) => { };

    // The viewer's own choice. Without it strobes hold steady and hard edges fade, whatever the tableau says.
    public bool FlashingGranted => consent.Book.Grants.Flashing;

    public bool UsesFlashing => realiser.Editor.Current.UsesFlashing();

    public bool IsSoftenedHere => UsesFlashing && !FlashingGranted;

    // The limit this viewer's lights are held to, if they chose one.
    public FlashLimit FlashLimit => consent.Book.FlashLimit;

    public FlashReport Limiter => lights.Desk.Limiter;

    public string LimiterSays => Limiter.Describe();

    public bool EffectsFollowTheirOwnLength
    {
        get => effects.FollowsEffectLengths;
        set => effects.FollowsEffectLengths = value;
    }

    public TimeSpan EffectPeriodOf(string path) => effects.PeriodOf(path);

    public int? EffectEndFrameOf(string path) => effects.TimelineEndFrameOf(path);

    // The bar keeps starting where it last started, so typing a new speed does not throw the downbeat somewhere else.
    public bool SetBpm(float beatsPerMinute, int? beatsPerBar = null, string? gesture = null)
    {
        var now = show.Seconds;
        var downbeat = Tempo is { } playing
            ? playing.AnchorMs + (long)Math.Round(Math.Floor(playing.BeatsAt(now) / playing.BeatsPerBar) * playing.BeatsPerBar * playing.SecondsPerBeat * 1000d)
            : show.NowMs;
        return Core.Beat.Tempo.Sound(beatsPerMinute, downbeat, beatsPerBar ?? Tempo?.BeatsPerBar ?? Core.Beat.Tempo.UsualBeatsPerBar) is { } tempo
            && Keep(tempo, gesture);
    }

    // Each tap is a beat heard now. From the third tap on the tempo follows the taps.
    public Tempo? Tap()
    {
        taps.Tap(show.NowMs);
        var heard = taps.Estimate(Tempo?.BeatsPerBar ?? Core.Beat.Tempo.UsualBeatsPerBar);
        return heard is not null && Keep(heard, TapGesture) ? heard : null;
    }

    public void ForgetTaps() => taps.Reset();

    // The bar starts on the beat now sounding.
    public bool DownbeatNow() => Tempo is { } tempo && Keep(tempo.WithDownbeatAt(show.Seconds), null);

    public bool Clear()
    {
        taps.Reset();
        return Change(scene => scene with { Tempo = null }, null);
    }

    public LightAnimation? AnimationOf(Guid lightId) => realiser.Editor.Current.Lights.Find(light => light.Id == lightId)?.Animation;

    public IReadOnlyList<Guid> LightsIn(string group) => [.. realiser.Editor.Current.Lights.Where(light => light.Group == group).Select(light => light.Id)];

    // Where each light of a chase or pattern stands in its run, for showing the order before it plays.
    public GroupPlace PlaceOf(Guid lightId) => LightChoreography.Of(realiser.Editor.Current.Lights).PlaceOf(lightId);

    public bool Animate(IReadOnlyCollection<Guid> lightIds, LightAnimation animation, string? gesture = null)
    {
        var sound = LightAnimation.Sound(animation, LightChoreography.FastestColourCycle);
        return Change(scene => scene.Animated(lightIds.ToHashSet(), sound), gesture);
    }

    public bool AnimateGroup(string group, LightAnimation animation, string? gesture = null) => Animate(LightsIn(group), animation, gesture);

    public Motion? MotionOf(Guid id) => realiser.Editor.Current.MotionOf(id);

    // Null stills the items. Refused when more furnishings would move than a stage may hold.
    public bool Move(IReadOnlyCollection<Guid> ids, Motion? motion, string? gesture = null) =>
        Change(scene => scene.Moving(ids.ToHashSet(), motion), gesture);

    public bool SpreadAlongTheirMotion(IReadOnlyList<Guid> ids) => Change(scene => scene.SpreadAlongTheirMotion(ids), null);

    // Hangs a ring of turning spotlights at the centre, as one group. Answers with the lights it added.
    public IReadOnlyList<Guid> StampDiscoBall(Vector3 centre, int spots = DiscoBall.UsualSpots)
    {
        var ball = DiscoBall.At(centre, Guid.NewGuid, spots);
        return Change(scene => scene with { Lights = scene.Lights.AddRange(ball.Lights) }, null) ? [.. ball.Lights.Select(light => light.Id)] : [];
    }

    private bool Keep(Tempo tempo, string? gesture) => Change(scene => scene with { Tempo = tempo }, gesture);

    // An edit made here is said to have been refused, or to have left locked items alone, as one made through the studio's other panels is.
    private bool Change(Func<Scene, Scene> change, string? gesture)
    {
        if (!CanEdit)
        {
            return false;
        }

        var editor = realiser.Editor;
        if (!editor.Apply(change, gesture))
        {
            Say(SceneBudget.WhyNotAdmitted(change(editor.Current)) ?? SceneBudget.OverTheLimit, true);
            return false;
        }

        if (editor.LockedLeftAlone is > 0 and var skipped)
        {
            Say(LockedItems.Skipped(skipped), false);
        }

        return true;
    }
}
