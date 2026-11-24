using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Scenes;

// Draws the nearest of a scene's items within the player's limits, and skips the rest.
public sealed class ShowingLimiter
{
    // The choice is made again only after the player has walked this far, so items at the edge do not flicker.
    public const float WalkBeforeChoosingAgain = 2f;

    private (Scene Admitted, ShowingLimits Under, Vector3? From)? lastChoice;
    private HashSet<Guid> skipped = [];

    public ShowingLimits Limits
    {
        get;
        set => field = (value ?? ShowingLimits.Everything).Tidied();
    } = ShowingLimits.Everything;

    public SkippedByLimits Skipped { get; private set; }

    // How many of the skipped were left out for being too far away rather than for being too many.
    public int SkippedForDistance { get; private set; }

    public bool AppliesTo(bool isSomeoneElses) => (isSomeoneElses || Limits.AlsoForMyOwnScenes) && !Limits.ChangesNothing;

    public float LightStrength(bool isSomeoneElses) => AppliesTo(isSomeoneElses) ? Limits.LightStrength : 1f;

    // Chooses from the scene as admitted and trims the scene as performed, so cues never bring back what was skipped.
    public Scene Limit(Scene admitted, Scene performed, Vector3? viewer, bool isSomeoneElses)
    {
        if (!AppliesTo(isSomeoneElses))
        {
            (lastChoice, skipped, Skipped, SkippedForDistance) = (null, [], default, 0);
            return performed;
        }

        Choose(admitted, viewer);
        var limited = skipped.Count == 0
            ? performed
            : performed with
            {
                Furnishings = performed.Furnishings.RemoveAll(item => skipped.Contains(item.Id)),
                Lights = performed.Lights.RemoveAll(item => skipped.Contains(item.Id)),
                Effects = performed.Effects.RemoveAll(item => skipped.Contains(item.Id)),
            };

        if (!Limits.Movement)
        {
            limited = limited with
            {
                Furnishings = limited.Furnishings.ConvertAll(item => item.Motion is null ? item : item with { Motion = null }),
                Lights = limited.Lights.ConvertAll(item => item.Motion is null ? item : item with { Motion = null }),
                Effects = limited.Effects.ConvertAll(item => item.Motion is null ? item : item with { Motion = null }),
            };
        }

        if (!Limits.LightAnimation)
        {
            limited = limited with { Lights = limited.Lights.ConvertAll(item => item.Animation.Kind == LightAnimationKind.Steady ? item : item with { Animation = LightAnimation.Steady }) };
        }

        if (!Limits.Shadows)
        {
            limited = limited with { Lights = limited.Lights.ConvertAll(item => item.Shadows == LightShadows.None ? item : item with { Shadows = LightShadows.None }) };
        }

        if (Limits.LargestEffects < EffectLook.LargestSize || Limits.BrightestEffects < EffectLook.BrightestTint)
        {
            limited = limited with { Effects = limited.Effects.ConvertAll(Toned) };
        }

        return limited;
    }

    private SceneEffect Toned(SceneEffect effect)
    {
        if (effect.Look is not { } look)
        {
            return effect;
        }

        var toned = look with
        {
            Size = Vector3.Min(look.Size, new Vector3(Limits.LargestEffects)),
            Tint = Vector3.Min(look.Tint, new Vector3(Limits.BrightestEffects)),
        };
        return toned == look ? effect : effect with { Look = toned };
    }

    private void Choose(Scene admitted, Vector3? viewer)
    {
        if (lastChoice is { } last && ReferenceEquals(last.Admitted, admitted) && last.Under == Limits && !HasWalked(last.From, viewer))
        {
            return;
        }

        lastChoice = (admitted, Limits, viewer);
        var furnishings = Beyond(admitted.Furnishings, item => item.Id, item => item.Placement.Position, Limits.Furnishings, viewer);
        var lights = Beyond(admitted.Lights, item => item.Id, item => item.Position, Limits.Lights, viewer);
        var effects = Beyond(admitted.Effects, item => item.Id, item => item.Position, Limits.Effects, viewer);
        skipped = [.. furnishings, .. lights, .. effects];
        Skipped = new SkippedByLimits(furnishings.Count, lights.Count, effects.Count);
        SkippedForDistance = PastTheDistance(admitted.Furnishings, item => item.Placement.Position, viewer)
            + PastTheDistance(admitted.Lights, item => item.Position, viewer)
            + PastTheDistance(admitted.Effects, item => item.Position, viewer);
    }

    // The items past the distance limit, then the farthest of the rest beyond the most allowed.
    private List<Guid> Beyond<T>(ImmutableList<T> items, Func<T, Guid> id, Func<T, Vector3> at, int most, Vector3? viewer)
    {
        if (viewer is not { } from)
        {
            return [.. items.Skip(most).Select(id)];
        }

        var farthest = Limits.Distance is { } distance ? distance * distance : float.PositiveInfinity;
        var byNearness = items.Select(item => (Id: id(item), Away: Vector3.DistanceSquared(at(item), from))).OrderBy(item => item.Away).ToList();
        return [.. byNearness.Where((item, index) => item.Away > farthest || index >= most).Select(item => item.Id)];
    }

    private int PastTheDistance<T>(ImmutableList<T> items, Func<T, Vector3> at, Vector3? viewer) =>
        viewer is { } from && Limits.Distance is { } distance ? items.Count(item => Vector3.DistanceSquared(at(item), from) > distance * distance) : 0;

    private static bool HasWalked(Vector3? from, Vector3? to) => (from, to) switch
    {
        (null, null) => false,
        ({ } before, { } now) => Vector3.Distance(before, now) > WalkBeforeChoosingAgain,
        _ => true,
    };
}
