using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Stages;

// The land of one plot, a box turned about the upright axis, read from the game's ward layouts. A yard's dressing and
// environment keep to it: they show in full on the land and a little past its edge, then fade out as one walks away.
public readonly record struct PlotLand(int Territory, int Plot, Vector2 Middle, float Turn, Vector2 Half)
{
    public const float Margin = 2f;
    public const float FadeDistance = 10f;

    public static PlotLand? Of(uint territory, int plot) =>
        Array.Find(PlotTable.Plots, land => land.Territory == territory && land.Plot == plot) is { Territory: > 0 } found ? found : null;

    public static PlotLand? Of(StageLocation yard) => yard.Kind == StageKind.Yard ? Of(yard.TerritoryType, yard.Plot) : null;

    // Across and along the plot, from its middle.
    private Vector2 Local(Vector3 position)
    {
        var (dx, dz) = (position.X - Middle.X, position.Z - Middle.Y);
        var (sin, cos) = MathF.SinCos(Turn);
        return new Vector2(cos * dx - sin * dz, sin * dx + cos * dz);
    }

    public bool Holds(Vector3 position)
    {
        var local = Vector2.Abs(Local(position));
        return local.X <= Half.X + Margin && local.Y <= Half.Y + Margin;
    }

    public float BeyondTheEdge(Vector3 position) => Vector2.Max(Vector2.Abs(Local(position)) - Half, Vector2.Zero).Length();

    public float WeightAt(Vector3 position)
    {
        var beyond = BeyondTheEdge(position) - Margin;
        if (beyond <= 0f)
        {
            return 1f;
        }

        if (beyond >= FadeDistance)
        {
            return 0f;
        }

        var remaining = 1f - beyond / FadeDistance;
        return remaining * remaining * (3f - 2f * remaining);
    }

    // A Projection Anchor on a housing street keeps this far clear of every plot's land, as Lantern holds it to.
    public const float ClearOfAnAnchor = 2f;

    // The first plot of the territory an anchor of this footprint would come too close to, on a housing street.
    public static PlotLand? CoveredBy(uint territory, AnchorFootprint footprint, Vector3 anchor) =>
        PlotTable.Plots.Where(land => land.Territory == territory && land.IsCoveredBy(footprint, anchor)).Cast<PlotLand?>().FirstOrDefault();

    // Whether an anchor's outline comes within the clearance of this land: a circle by distance, a box by separating axes.
    public bool IsCoveredBy(AnchorFootprint footprint, Vector3 anchor)
    {
        var half = Half + new Vector2(ClearOfAnAnchor);
        if (footprint.Shape == AnchorShape.Circle)
        {
            return Vector2.Max(Vector2.Abs(Local(anchor)) - half, Vector2.Zero).Length() < footprint.Half.X;
        }

        var (sin, cos) = MathF.SinCos(Turn);
        var middle = Middle;
        Vector2 World(float across, float along) => new(middle.X + cos * across + sin * along, middle.Y - sin * across + cos * along);
        Vector2[] land = [World(half.X, half.Y), World(-half.X, half.Y), World(-half.X, -half.Y), World(half.X, -half.Y)];
        Vector2[] outline = [.. footprint.OutlinePoints(anchor).Select(point => new Vector2(point.X, point.Z))];
        var (footSin, footCos) = MathF.SinCos(footprint.Turn);
        Vector2[] axes = [new(cos, -sin), new(sin, cos), new(footCos, -footSin), new(footSin, footCos)];
        return axes.All(axis =>
        {
            var (landFrom, landTo) = (land.Min(point => Vector2.Dot(point, axis)), land.Max(point => Vector2.Dot(point, axis)));
            var (footFrom, footTo) = (outline.Min(point => Vector2.Dot(point, axis)), outline.Max(point => Vector2.Dot(point, axis)));
            return landFrom < footTo && footFrom < landTo;
        });
    }

    // A circle about the land, for the venue directory.
    public float Radius => Half.Length() + Margin;

    public IEnumerable<Guid> OffTheLand(Scene scene)
    {
        var land = this;
        return scene.Furnishings.Where(item => !land.Holds(item.Placement.Position)).Select(item => item.Id)
            .Concat(scene.Lights.Where(item => !land.Holds(item.Position)).Select(item => item.Id))
            .Concat(scene.Effects.Where(item => !land.Holds(item.Position)).Select(item => item.Id))
            .Concat(scene.Zones.Where(item => !land.Holds(item.Placement().Position)).Select(item => item.Id));
    }

    // The yard as it may be shown and shared: what stands off the land is left out.
    public Scene KeptTo(Scene scene) => OffTheLand(scene).ToList() is { Count: > 0 } off ? off.Aggregate(scene, (kept, id) => kept.Without(id)) : scene;

    // A cue may carry a zone off the land, where it is no more shown than one placed there.
    public ImmutableList<Zone> KeptTo(ImmutableList<Zone> zones)
    {
        var land = this;
        return zones.Exists(zone => !land.Holds(zone.Centre)) ? zones.RemoveAll(zone => !land.Holds(zone.Centre)) : zones;
    }
}
