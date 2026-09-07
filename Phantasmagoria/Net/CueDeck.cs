using Google.Protobuf;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Net;

// The cues of the stage the player stands on: what a cue pad and a timeline editor work through.
// Editing changes the tableau like any other edit and can be undone. Firing and stopping go to Lantern, which
// starts the cue for everyone at one moment. What comes back is laid over the tableau every frame by Perform.
// A rehearsal plays a cue for this player alone, on top of whatever is being performed.
internal sealed class CueDeck(SceneRealiser realiser, TableauSharing sharing, EnvironmentDirector director)
{
    public const int UsualResetMs = 2000;

    private sealed record Rehearsal(string StageKey, Guid CueId, long StartedAtMs, int? HeldAtMs);

    private readonly CuePlayback playback = new();
    private Rehearsal? rehearsal;
    private (Performance Beneath, Guid CueId, long StartedAtMs, Performance Whole)? layered;
    private (Scene Asked, Performance Performing, long AtMs, Scene Shown)? lastShown;

    public IReadOnlyList<Cue> Cues => realiser.Editor.Current.Cues;

    // Lantern's clock where it is known, and this computer's until then.
    public long NowMs => sharing.ServerTimeMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public string? WhyNotEdit =>
        realiser.Stage is null ? "You're not in a house, so there's no scene to add cues to."
        : sharing.IsClosedHere ? "Only the venue's hosts can change its cues."
        : null;

    public bool CanEdit => WhyNotEdit is null;

    // Where an edit that was refused is explained. The studio sets it to its status line.
    public Action<string> SayWhyNot { get; set; } = _ => { };

    public string? WhyNotFire =>
        sharing.IsClosedHere ? "Only the venue's hosts can fire cues."
        : sharing.Stage is not { } stage ? "This house isn't one of your groups' venues. You can only preview cues here."
        : !stage.MayPublish ? "Only the venue's hosts can fire cues."
        : !sharing.IsLive ? "The live connection to Lantern isn't open."
        : null;

    public bool CanFire => WhyNotFire is null;

    // What Lantern last refused, among the other notices about this stage.
    public string? Notice => sharing.Notice;

    // What is being performed for everyone here, in the order it was fired.
    public IReadOnlyList<PlayingCue> Playing => sharing.Playing.Described(realiser.Editor.Current.Cues, NowMs);

    // The plays as Lantern told them, with their times on its clock.
    public Performance Performed => sharing.Playing;

    // A show Lantern is running here by itself, which a host can take over and hand back.
    public AutomatedShow? Automation => sharing.Automation;

    public bool TakeOver() => Steer(new Wire.Envelope { TakeOver = new Wire.TakeOver() });

    public bool HandBack() => Steer(new Wire.Envelope { HandBack = new Wire.HandBack() });

    public bool IsRehearsing => rehearsal is not null;

    // The cue being rehearsed and how far along it is, whether running or held at one moment.
    public PlayingCue? Rehearsing
    {
        get
        {
            var now = NowMs;
            var whole = Performing(now);
            if (rehearsal is null)
            {
                return null;
            }

            var described = new Performance([whole.Plays[^1]]).Described(realiser.Editor.Current.Cues, now);
            return described.Count > 0 ? described[0] : null;
        }
    }

    public Cue? Find(Guid id) => realiser.Editor.Current.CueWith(id);

    public Guid? Add(string label, int durationMs = 5000)
    {
        var cue = Cue.Blank(Guid.NewGuid(), label, durationMs);
        return Put(cue) ? cue.Id : null;
    }

    // Adds the cue, or replaces the one with its id. Refused when the stage would hold more than it may.
    public bool Put(Cue cue, string? gesture = null) =>
        CanEdit && cue.Id != Guid.Empty && Apply(scene => scene.WithCue(cue), gesture) && Find(cue.Id) is not null;

    // The pad and the keys that fire cues follow the order of the cues.
    public bool Move(Guid id, int by) => CanEdit && Apply(scene => scene.WithCueMoved(id, by), null);

    public Guid? Duplicate(Guid id)
    {
        if (Find(id) is not { } cue)
        {
            return null;
        }

        var copy = cue with { Id = Guid.NewGuid(), Label = $"{cue.Label} copy" };
        return Put(copy) ? copy.Id : null;
    }

    public bool Remove(Guid id) => CanEdit && Find(id) is not null && realiser.Editor.Apply(scene => scene.WithoutCue(id));

    public bool Rename(Guid id, string label) => Change(id, cue => cue.Named(label), null);

    public bool SetDuration(Guid id, int durationMs, string? gesture = null) => Change(id, cue => cue.Lasting(durationMs), gesture);

    // A cue that is full drops the track it has no room for, and that is said and not left to look like a success.
    public bool PutTrack(Guid id, CueTrack track, string? gesture = null) =>
        Find(id) is { Tracks.Count: >= CueLimits.TracksInACue } full && full.TrackFor(track.Target) is null
            ? Refuse(CueLimits.TooManyTracks)
            : Change(id, cue => cue.WithTrack(track), gesture);

    public bool RemoveTrack(Guid id, CueTarget target) => Change(id, cue => cue.WithoutTrack(target), null);

    public bool PutKeyframe(Guid id, CueTarget target, Keyframe keyframe, string? gesture = null) =>
        Find(id)?.TrackFor(target) is { Keyframes.Count: >= CueLimits.KeyframesInATrack } full && !full.Keyframes.Exists(held => held.AtMs == keyframe.AtMs)
            ? Refuse(CueLimits.TooManyKeyframesInATrack)
            : Change(id, cue => cue.WithKeyframe(target, keyframe), gesture);

    public bool MoveKeyframe(Guid id, CueTarget target, int fromMs, int toMs, string? gesture = null) =>
        Change(id, cue => cue.WithKeyframeMoved(target, fromMs, toMs), gesture);

    public bool RemoveKeyframe(Guid id, CueTarget target, int atMs) => Change(id, cue => cue.WithoutKeyframe(target, atMs), null);

    // The state a furnishing's model starts in by itself, where the model names one.
    public Func<FurnishingModel, int?> RestingStateOf { get; set; } = _ => null;

    // Where a target stands in the tableau itself: the value to start a new keyframe from.
    public CueValue? BaseValueOf(CueTarget target) => target.Kind == CueTargetKind.FurnishingState
        ? realiser.Editor.Current.Furnishings.Find(furnishing => furnishing.Id == target.Item) is { } furnishing && RestingStateOf(furnishing.Model) is { } state
            ? CueValue.InState(state)
            : null
        : CueEvaluator.BaseValue(realiser.Editor.Current, target, Real);

    public bool Fire(Guid id)
    {
        if (!CanFire || Find(id) is null)
        {
            return false;
        }

        rehearsal = null;
        sharing.Direct(new Wire.Envelope { Fire = new Wire.FireCue { CueId = WireOf(id) } });
        return true;
    }

    // The cue lets go of the stage, which returns over the fade to whatever lies beneath it.
    public bool Stop(Guid id, int fadeMs = 0) => Release([id], fadeMs);

    // Cuts straight to the base look.
    public bool StopAll() => Release([], 0);

    public bool ResetToBase(int fadeMs = UsualResetMs) => Release([], fadeMs);

    public bool Rehearse(Guid id) => Rehearse(id, heldAtMs: null);

    // Shows the cue frozen at one moment of its run, for this player alone.
    public bool Scrub(Guid id, int atMs) => Rehearse(id, Math.Max(atMs, 0));

    public void EndRehearsal() => rehearsal = null;

    public Scene Perform(Scene scene)
    {
        var now = NowMs;
        var performing = Performing(now);
        if (lastShown is { } last && ReferenceEquals(last.Asked, scene) && ReferenceEquals(last.Performing, performing) && last.AtMs == now)
        {
            return last.Shown;
        }

        var shown = playback.Shown(scene, performing, now, Real);
        lastShown = (scene, performing, now, shown);
        return shown;
    }

    // The environment tracks of what was last performed, for the director to lay over each player's own zones.
    public (IPerformedLook? Look, long AtMs) PerformedLook => (playback.Plan is { PerformsTheEnvironment: true } plan ? plan : null, NowMs);

    private RealEnvironment Real => new(director.LastReal, director.LastRealDayTimeSeconds);

    private bool Change(Guid id, Func<Cue, Cue> change, string? gesture) =>
        CanEdit && Find(id) is not null && Apply(scene => scene.CueWith(id) is { } cue ? scene.WithCue(change(cue)) : scene, gesture);

    // An edit the scene has no room for is refused, and whoever made it is told which limit it met.
    private bool Apply(Func<Scene, Scene> change, string? gesture) =>
        realiser.Editor.Apply(change, gesture) || Refuse(SceneBudget.WhyNotAdmitted(change(realiser.Editor.Current)) ?? SceneBudget.OverTheLimit);

    private bool Refuse(string whyNot)
    {
        SayWhyNot(whyNot);
        return false;
    }

    private bool Release(IReadOnlyList<Guid> ids, int fadeMs)
    {
        var wasRehearsing = rehearsal is not null;
        rehearsal = null;
        if (!CanFire)
        {
            return wasRehearsing;
        }

        var stop = new Wire.StopCues { ReleaseMs = (uint)Math.Clamp(fadeMs, 0, CueLimits.LongestReleaseMs) };
        stop.CueIds.AddRange(ids.Select(WireOf));
        sharing.Direct(new Wire.Envelope { Stop = stop });
        return true;
    }

    private bool Steer(Wire.Envelope request)
    {
        if (!CanFire || Automation is null)
        {
            return false;
        }

        sharing.Direct(request);
        return true;
    }

    private bool Rehearse(Guid id, int? heldAtMs)
    {
        if (!CanEdit || Find(id) is null || realiser.Stage is not { } stage)
        {
            return false;
        }

        rehearsal = new Rehearsal(stage.Key, id, NowMs, heldAtMs);
        return true;
    }

    private Performance Performing(long now)
    {
        if (rehearsal is { } stale && realiser.Stage?.Key != stale.StageKey)
        {
            rehearsal = null;
        }

        var beneath = sharing.Playing;
        if (rehearsal is not { } rehearsed)
        {
            return beneath;
        }

        var startedAt = rehearsed.HeldAtMs is { } held ? now - held : rehearsed.StartedAtMs;
        if (layered is not { } last || !ReferenceEquals(last.Beneath, beneath) || last.CueId != rehearsed.CueId || last.StartedAtMs != startedAt)
        {
            layered = last = (beneath, rehearsed.CueId, startedAt, beneath.Firing(rehearsed.CueId, startedAt));
        }

        return last.Whole;
    }

    private static ByteString WireOf(Guid id) => ByteString.CopyFrom(id.ToByteArray(bigEndian: true));
}
