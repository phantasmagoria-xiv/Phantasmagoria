using System.Numerics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

public enum ArrayShape
{
    Line,
    Circle,
    Grid,
}

public readonly record struct ArrayPlan(ArrayShape Shape, int Count, float Spacing, float Radius, float HeadingDegrees, bool TurnsWithTheRing)
{
    public static readonly ArrayPlan Default = new(ArrayShape.Line, 6, 1f, 2f, 0f, true);

    public IEnumerable<Placement> SpotsFrom(Placement first) => Shape switch
    {
        ArrayShape.Circle => ArrayFormation.Circle(first, Count, Radius, HeadingDegrees, TurnsWithTheRing),
        ArrayShape.Grid => ArrayFormation.Grid(first, Count, Spacing, HeadingDegrees),
        _ => ArrayFormation.Line(first, Count, Spacing, HeadingDegrees),
    };
}

public enum Solidity
{
    None,
    Some,
    All,
}

public sealed record Duplication(Scene After, IReadOnlySet<Guid> Copies);

public static class StudioEdits
{
    public static readonly Vector3 CopyOffset = new(0.6f, 0f, 0f);

    // One item's copy stays in its group. Copies of several arrive as groups of their own.
    public static Duplication Duplicated(this Scene scene, IReadOnlySet<Guid> ids, Func<Guid> newId)
    {
        if (ids.Count == 1)
        {
            var copyId = newId();
            return new Duplication(scene.WithCopyOf(ids.Single(), copyId, CopyOffset), new HashSet<Guid> { copyId });
        }

        var copies = scene.Only(ids).Moved(ids, CopyOffset).WithFreshIds(newId);
        return new Duplication(scene.Joined(copies), copies.Ids());
    }

    public static Scene Relit(this Scene scene, IReadOnlySet<Guid> ids, Func<SceneLight, SceneLight> change) =>
        scene with { Lights = scene.Lights.ConvertAll(light => ids.Contains(light.Id) ? change(light) : light) };

    public static Scene MadeSolid(this Scene scene, IReadOnlySet<Guid> ids, bool solid) =>
        scene with { Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id) && item.Model.CanCollide && item.Collides != solid ? item with { Collides = solid } : item) };

    public static Scene MadeHolograms(this Scene scene, IReadOnlySet<Guid> ids, Hologram? hologram) =>
        scene with { Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id) && item.Hologram != hologram ? item with { Hologram = hologram } : item) };

    // The hologram the chosen items share, null when none is one, and whether they disagree.
    public static (Hologram? Shared, bool Mixed, bool Any) HologramOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var chosen = scene.Furnishings.Where(item => ids.Contains(item.Id)).Select(item => item.Hologram).ToArray();
        return chosen.Length == 0 ? (null, false, false) : (chosen.FirstOrDefault(each => each is not null), chosen.Distinct().Count() > 1, true);
    }

    // Only the chosen items the game can dye take the dye. The rest stay as they are.
    public static Scene Dyed(this Scene scene, IReadOnlySet<Guid> ids, int dye, Func<FurnishingModel, bool> dyeable) =>
        scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item =>
                ids.Contains(item.Id) && dyeable(item.Model) && item.Dye != FurnishingDye.Clean(dye, item.Model) ? item with { Dye = FurnishingDye.Clean(dye, item.Model) } : item),
        };

    // The dye the chosen dyeable items share and whether they disagree. Null when none of them can be dyed.
    public static (int Shared, bool Mixed)? DyeOf(this Scene scene, IReadOnlySet<Guid> ids, Func<FurnishingModel, bool> dyeable)
    {
        var dyes = scene.Furnishings.Where(item => ids.Contains(item.Id) && dyeable(item.Model)).Select(item => item.Dye).ToArray();
        return dyes.Length == 0 ? null : (dyes[0], dyes.Distinct().Count() > 1);
    }

    public static (LightShadows Shared, bool Mixed)? ShadowsOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var shadows = scene.Lights.Where(light => ids.Contains(light.Id)).Select(light => light.Shadows).ToArray();
        return shadows.Length == 0 ? null : (shadows[0], shadows.Distinct().Count() > 1);
    }

    public static Solidity? SolidityOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var chosen = scene.Furnishings.Where(item => ids.Contains(item.Id) && item.Model.CanCollide).ToArray();
        return chosen.Length == 0 ? null
            : chosen.All(item => item.Collides) ? Solidity.All
            : chosen.Any(item => item.Collides) ? Solidity.Some
            : Solidity.None;
    }

    public static Scene RelitThroughout(this Scene scene, Func<SceneLight, SceneLight> change) =>
        scene with { Lights = scene.Lights.ConvertAll(change) };

    // Only what was changed between before and after is carried over, so lights edited together keep what sets them apart.
    public static LightLook Carrying(this LightLook target, LightLook before, LightLook after) => target with
    {
        Color = after.Color != before.Color ? after.Color : target.Color,
        Intensity = after.Intensity != before.Intensity ? after.Intensity : target.Intensity,
        Range = after.Range != before.Range ? after.Range : target.Range,
        FalloffFactor = after.FalloffFactor != before.FalloffFactor ? after.FalloffFactor : target.FalloffFactor,
        ConeAngleDegrees = after.ConeAngleDegrees != before.ConeAngleDegrees ? after.ConeAngleDegrees : target.ConeAngleDegrees,
    };

    public static LightAnimation Carrying(this LightAnimation target, LightAnimation before, LightAnimation after) => target with
    {
        Kind = after.Kind != before.Kind ? after.Kind : target.Kind,
        CyclesPerSecond = after.CyclesPerSecond != before.CyclesPerSecond ? after.CyclesPerSecond : target.CyclesPerSecond,
        Depth = after.Depth != before.Depth ? after.Depth : target.Depth,
    };

    public static int MostInAnArrayOf(OutlineKind kind, int largestFurnishingArray) => kind switch
    {
        OutlineKind.Light => SceneBudget.Lights,
        OutlineKind.Effect => SceneBudget.Effects,
        _ => largestFurnishingArray,
    };
}
