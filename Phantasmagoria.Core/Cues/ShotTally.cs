using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Cues;

// How many times each effect has been fired on this stage so far. The count only ever goes up: a play Lantern forgets,
// a cue stopped or run again, or a clock that steps back a little never takes a shot away, so no stage is asked to
// play an effect twice for one keyframe. A rehearsal held at one moment is made afresh every frame. Each one takes
// over the count of the one it replaces, so it fires nothing until the playhead is moved past a keyframe.
public sealed class ShotTally
{
    // A play made afresh starts within a frame or two of the one it replaces, and a cue Lantern fires again starts
    // seconds after the play it forgets, which must have finished and settled first.
    private const long RemadeWithinMs = 1000;

    private readonly Dictionary<Guid, int> fired = [];
    private readonly List<(Guid Effect, Guid Cue, long StartedAtMs)> gone = [];
    private readonly List<((Guid Effect, Guid Cue, long StartedAtMs) Key, int Shots)> kept = [];
    private Dictionary<(Guid Effect, Guid Cue, long StartedAtMs), int> counted = [];
    private Dictionary<(Guid Effect, Guid Cue, long StartedAtMs), int> counting = [];

    public bool HasFired => fired.Count > 0;

    public Scene Over(Scene shown, CuePlan plan, long timeMs)
    {
        if (plan.Fires || counted.Count > 0)
        {
            Count(plan, timeMs);
        }

        if (fired.Count == 0)
        {
            return shown;
        }

        var effects = shown.Effects;
        for (var index = 0; index < shown.Effects.Count; index++)
        {
            var effect = shown.Effects[index];
            if (fired.TryGetValue(effect.Id, out var shots) && effect.Shots != shots)
            {
                effects = effects.SetItem(index, effect with { Shots = shots });
            }
        }

        return ReferenceEquals(effects, shown.Effects) ? shown : shown with { Effects = effects };
    }

    private void Count(CuePlan plan, long timeMs)
    {
        counting.Clear();
        foreach (var (effect, play, shots) in plan.ShotsAt(timeMs))
        {
            var key = (effect, play.CueId, play.StartedAtMs);
            counting[key] = counting.GetValueOrDefault(key) + shots;
        }

        gone.Clear();
        kept.Clear();
        foreach (var key in counted.Keys)
        {
            if (!counting.ContainsKey(key))
            {
                gone.Add(key);
            }
        }

        foreach (var (key, shots) in counting)
        {
            var (before, remade) = (0, false);
            if (counted.TryGetValue(key, out var held))
            {
                before = held;
            }
            else if (gone.FindIndex(old => old.Effect == key.Effect && old.Cue == key.Cue && Math.Abs(old.StartedAtMs - key.StartedAtMs) < RemadeWithinMs) is >= 0 and var replaced)
            {
                (before, remade) = (counted[gone[replaced]], true);
                gone.RemoveAt(replaced);
            }

            if (shots > before)
            {
                fired[key.Effect] = fired.GetValueOrDefault(key.Effect) + shots - before;
            }

            kept.Add((key, remade ? shots : Math.Max(shots, before)));
        }

        foreach (var (key, shots) in kept)
        {
            counting[key] = shots;
        }

        (counted, counting) = (counting, counted);
    }
}
