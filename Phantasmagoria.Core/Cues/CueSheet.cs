using System.Collections.Immutable;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Cues;

// Editing a tableau's cues. Every cue that enters a scene this way is tidied first.
public static class CueSheet
{
    public static Cue? CueWith(this Scene scene, Guid id) => scene.Cues.Find(cue => cue.Id == id);

    public static Scene WithCue(this Scene scene, Cue cue)
    {
        var tidied = cue.Tidied();
        return scene.Cues.FindIndex(held => held.Id == cue.Id) is >= 0 and var index
            ? scene.Cues[index].Equals(tidied) ? scene : scene with { Cues = scene.Cues.SetItem(index, tidied) }
            : scene with { Cues = scene.Cues.Add(tidied) };
    }

    public static Scene WithoutCue(this Scene scene, Guid id) =>
        scene.CueWith(id) is null ? scene : scene with { Cues = scene.Cues.RemoveAll(cue => cue.Id == id) };

    public static Cue Named(this Cue cue, string label) => (cue with { Label = label }).Tidied();

    // Keyframes past the new end are brought back to it.
    public static Cue Lasting(this Cue cue, int durationMs)
    {
        var lasting = Math.Clamp(durationMs, 0, CueLimits.LongestMs);
        var within = cue.Tracks.ConvertAll(track =>
            track with { Keyframes = track.Keyframes.ConvertAll(keyframe => keyframe with { AtMs = Math.Min(keyframe.AtMs, lasting) }) });
        return (cue with { DurationMs = lasting, Tracks = within }).Tidied();
    }

    public static Cue WithTrack(this Cue cue, CueTrack track)
    {
        var tracks = cue.Tracks.FindIndex(held => held.Target == track.Target) is >= 0 and var index
            ? cue.Tracks.SetItem(index, track)
            : cue.Tracks.Add(track);
        return (cue with { Tracks = tracks }).Tidied();
    }

    public static Cue WithoutTrack(this Cue cue, CueTarget target) =>
        cue with { Tracks = cue.Tracks.RemoveAll(track => track.Target == target) };

    // Takes the place of a keyframe already at that time.
    public static Cue WithKeyframe(this Cue cue, CueTarget target, Keyframe keyframe)
    {
        var held = cue.TrackFor(target)?.Keyframes ?? [];
        return cue.WithTrack(new CueTrack(target, held.RemoveAll(other => other.AtMs == keyframe.AtMs).Add(keyframe)));
    }

    public static Cue WithoutKeyframe(this Cue cue, CueTarget target, int atMs) => cue.TrackFor(target) is { } track
        ? cue.WithTrack(track with { Keyframes = track.Keyframes.RemoveAll(keyframe => keyframe.AtMs == atMs) })
        : cue;

    public static Cue WithKeyframeMoved(this Cue cue, CueTarget target, int fromMs, int toMs)
    {
        var held = cue.TrackFor(target)?.Keyframes ?? [];
        var index = held.FindIndex(keyframe => keyframe.AtMs == fromMs);
        return index < 0 ? cue : cue.WithoutKeyframe(target, fromMs).WithKeyframe(target, held[index] with { AtMs = toMs });
    }

    // Every item and cue is given a new id, and the cues are pointed at the new items.
    public static ImmutableList<Cue> Following(this ImmutableList<Cue> cues, IReadOnlyDictionary<Guid, Guid> renumbered, Func<Guid> newId) =>
        cues.ConvertAll(cue => cue with
        {
            Id = newId(),
            Tracks = cue.Tracks.ConvertAll(track =>
                renumbered.TryGetValue(track.Target.Item, out var item) ? track with { Target = track.Target with { Item = item } } : track),
        });

    public static ImmutableList<Cue> WithGroupsRenamed(this ImmutableList<Cue> cues, IReadOnlyDictionary<string, string> renamed) =>
        cues.ConvertAll(cue => cue with
        {
            Tracks = cue.Tracks.ConvertAll(track =>
                track.Target.Group is { } group && renamed.TryGetValue(group, out var name) ? track with { Target = track.Target with { Group = name } } : track),
        });

    // Tracks that show or hide a group follow it to its new label. Where a cue already held a track for that label, the one that moved wins.
    // Cues no group moved under are given back as they were.
    public static ImmutableList<Cue> WithGroupsMoved(this ImmutableList<Cue> cues, Func<string, string> moved)
    {
        var following = cues.ConvertAll(cue =>
        {
            var targets = cue.Tracks
                .Where(track => track.Target.Group is { } group && moved(group) != group)
                .Select(track => CueTarget.ShowingGroup(moved(track.Target.Group!)))
                .ToHashSet();
            return targets.Count == 0
                ? cue
                : (cue with
                {
                    Tracks = cue.Tracks
                        .RemoveAll(track => targets.Contains(track.Target))
                        .ConvertAll(track => track.Target.Group is { } group ? track with { Target = track.Target with { Group = moved(group) } } : track),
                }).Tidied();
        });
        return following.Zip(cues).All(pair => ReferenceEquals(pair.First, pair.Second)) ? cues : following;
    }
}
