using System.Collections.Immutable;

namespace Phantasmagoria.Core.Cues;

// One firing of a cue. Times are on Lantern's clock, in milliseconds.
public sealed record Play(Guid CueId, long StartedAtMs, long? ReleasedAtMs = null, int ReleaseMs = 0)
{
    // How firmly the cue holds the stage: whole until it is released, then fading to nothing.
    public float WeightAt(long timeMs)
    {
        if (ReleasedAtMs is not { } released || timeMs < released)
        {
            return 1f;
        }

        return ReleaseMs <= 0 ? 0f : Math.Clamp(1f - (timeMs - released) / (float)ReleaseMs, 0f, 1f);
    }

    // When what switches rather than blends is handed back: halfway through the release.
    public long? GivesWayAtMs() => ReleasedAtMs is { } released ? released + ReleaseMs / 2 : null;
}

public enum PlayState
{
    Waiting,
    Running,
    Holding,
    Releasing,
}

public readonly record struct PlayingCue(Guid CueId, string Label, PlayState State, long ElapsedMs, int DurationMs, float Progress);

// What is being performed on a stage, in the order it was fired: cues running, and cues that have run and hold.
public sealed record Performance(ImmutableList<Play> Plays)
{
    public static readonly Performance Nothing = new([]);

    public bool IsEmpty => Plays.IsEmpty;

    public Performance Firing(Guid cueId, long startingAtMs) => new(Plays.Add(new Play(cueId, startingAtMs)));

    // Without a cue every one is released. A release that takes no time forgets the play at once.
    public Performance Releasing(Guid? cueId, long atMs, int overMs = 0)
    {
        bool IsMeant(Play play) => cueId is null || play.CueId == cueId;
        return overMs <= 0
            ? new(Plays.RemoveAll(IsMeant))
            : new(Plays.ConvertAll(play => play.ReleasedAtMs is null && IsMeant(play) ? play with { ReleasedAtMs = atMs, ReleaseMs = Math.Min(overMs, CueLimits.LongestReleaseMs) } : play));
    }

    public IReadOnlyList<PlayingCue> Described(ImmutableList<Cue> cues, long timeMs)
    {
        var described = new List<PlayingCue>();
        foreach (var play in Plays)
        {
            if (cues.Find(cue => cue.Id == play.CueId) is not { } cue || play.WeightAt(timeMs) <= 0f)
            {
                continue;
            }

            var elapsed = Math.Max(timeMs - play.StartedAtMs, 0);
            var state = play.ReleasedAtMs <= timeMs ? PlayState.Releasing
                : timeMs < play.StartedAtMs ? PlayState.Waiting
                : elapsed < cue.DurationMs ? PlayState.Running
                : PlayState.Holding;
            var progress = cue.DurationMs <= 0 ? (timeMs < play.StartedAtMs ? 0f : 1f) : Math.Clamp(elapsed / (float)cue.DurationMs, 0f, 1f);
            described.Add(new PlayingCue(cue.Id, cue.Label, state, Math.Min(elapsed, cue.DurationMs), cue.DurationMs, progress));
        }

        return described;
    }

    public bool Equals(Performance? other) => other is not null && Plays.SequenceEqual(other.Plays);

    public override int GetHashCode() => Plays.Count;
}
