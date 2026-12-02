using System.Numerics;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Stages;

// A place in the open world that must stay clear: an aetheryte, an aethernet shard, an NPC who serves players.
public readonly record struct ExclusionZone(Vector2 Middle, float Radius, string What)
{
    public const float AroundAnAetheryte = 12f;
    public const float AroundAShard = 8f;
    public const float AroundAnNpc = 4f;

    public bool Holds(Vector3 position) => Vector2.Distance(Middle, new Vector2(position.X, position.Z)) < Radius;
}

// The places of one territory that open-world stages keep clear of. No anchor may be set down over one, and nothing on an
// open-world stage is shown inside one. They are worked out from the game's own data where the plugin runs.
public sealed record ExclusionZones(uint TerritoryType, IReadOnlyList<ExclusionZone> Zones)
{
    public static readonly ExclusionZones None = new(0, []);

    public ExclusionZone? Holding(Vector3 position) => Zones.Where(zone => zone.Holds(position)).Cast<ExclusionZone?>().FirstOrDefault();

    // The first zone an anchor of this footprint would cover any part of.
    public ExclusionZone? CoveredBy(AnchorFootprint footprint, Vector3 anchor) =>
        Zones.Where(zone => footprint.InsideBy(anchor, new Vector3(zone.Middle.X, anchor.Y, zone.Middle.Y)) > -zone.Radius).Cast<ExclusionZone?>().FirstOrDefault();

    public IEnumerable<Guid> Inside(Scene scene)
    {
        if (Zones.Count == 0)
        {
            return [];
        }

        var zones = this;
        return scene.Furnishings.Where(item => zones.Holding(item.Placement.Position) is not null).Select(item => item.Id)
            .Concat(scene.Lights.Where(item => zones.Holding(item.Position) is not null).Select(item => item.Id))
            .Concat(scene.Effects.Where(item => zones.Holding(item.Position) is not null).Select(item => item.Id));
    }

    public Scene KeptClear(Scene scene) => Inside(scene).ToList() is { Count: > 0 } inside ? inside.Aggregate(scene, (kept, id) => kept.Without(id)) : scene;
}

// Open-world stages stand in towns and the open fields, read from the territory's intended use: never in duties, inn rooms,
// instanced or private areas. A housing ward's streets take them too, known from where the player stands rather than from this.
public static class OpenWorldGround
{
    public const uint Town = 0;
    public const uint Fields = 1;

    public static bool Allows(uint intendedUse) => intendedUse is Town or Fields;
}
