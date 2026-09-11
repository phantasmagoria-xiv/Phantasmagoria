using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Cues;

// Evaluates a stage frame after frame, handing back the very same lists while nothing in them has changed,
// so the stages that realise them are not asked to look again at what they already show.
// An effect's shots are counted here and only ever go up, so its stage plays it once for each one.
public sealed class CuePlayback
{
    private readonly ShotTally shots = new();
    private CuePlan? plan;
    private Scene? lastShown;

    // The plan last evaluated, for whoever lays its environment tracks over a look of their own.
    public CuePlan? Plan => plan;

    public Scene Shown(Scene scene, Performance performance, long timeMs, RealEnvironment real = default)
    {
        if (plan is null || !ReferenceEquals(plan.Cues, scene.Cues) || !ReferenceEquals(plan.Performance, performance))
        {
            plan = CuePlan.For(scene.Cues, performance);
        }

        if (plan.ChangesNothing && !shots.HasFired)
        {
            lastShown = null;
            return scene;
        }

        var shown = shots.Over(plan.Evaluate(scene, timeMs, real), plan, timeMs);
        if (lastShown is { } before && !ReferenceEquals(shown, scene))
        {
            shown = shown with
            {
                Furnishings = shown.Furnishings.SequenceEqual(before.Furnishings) ? before.Furnishings : shown.Furnishings,
                Lights = shown.Lights.SequenceEqual(before.Lights) ? before.Lights : shown.Lights,
                Effects = shown.Effects.SequenceEqual(before.Effects) ? before.Effects : shown.Effects,
                Zones = shown.Zones.SequenceEqual(before.Zones) ? before.Zones : shown.Zones,
            };
        }

        lastShown = shown;
        return shown;
    }
}
