using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Stages;

// An open-world stage, where its Projection Anchor was set down. Its dressing and environment keep to its footprint: the
// environment fades in over the footprint's last yalms inside the outline, and nothing in the open world is ever solid.
public sealed record SiteAnchor(Guid Id, uint WorldId, uint TerritoryType, int Instance, Vector3 Position, AnchorFootprint Footprint)
{
    // A lamp may lean this far past the outline, as Lantern allows.
    public const float Margin = 1f;

    // The stage is noticed, and the Playbill asks about it, this far outside its outline. It is left a little further out.
    public const float NoticeRing = 15f;
    public const float LeavingRoom = 5f;

    public string StageKey => SiteKey.For(Id);

    public AnchorBudget Budget => AnchorBudget.For(Footprint.Size);

    // Any instance, or the one the player is in, of the same territory on the world they are on.
    public bool StandsIn(StageLocation location, int instance) =>
        location.Kind is StageKind.OpenWorld or StageKind.Site
        && location.WorldId == WorldId
        && location.TerritoryType == TerritoryType
        && (Instance == 0 || Instance == instance);

    public bool Holds(Vector3 position) => Footprint.Holds(Position, position, Margin);

    public float InsideBy(Vector3 position) => Footprint.InsideBy(Position, position);

    public bool IsEnteredAt(Vector3 position) => InsideBy(position) >= 0f;

    public bool IsNoticedAt(Vector3 position) => InsideBy(position) >= -NoticeRing;

    public bool IsLeftAt(Vector3 position) => InsideBy(position) < -(NoticeRing + LeavingRoom);

    public float WeightAt(Vector3 position) => Footprint.WeightAt(Position, position);

    public IEnumerable<Guid> OffTheStage(Scene scene)
    {
        var site = this;
        return scene.Furnishings.Where(item => !site.Holds(item.Placement.Position)).Select(item => item.Id)
            .Concat(scene.Lights.Where(item => !site.Holds(item.Position)).Select(item => item.Id))
            .Concat(scene.Effects.Where(item => !site.Holds(item.Position)).Select(item => item.Id))
            .Concat(scene.Zones.Where(item => !site.Holds(item.Placement().Position)).Select(item => item.Id));
    }

    // The stage as it may be shown and shared: what stands off the footprint is left out, and nothing is solid.
    public Scene KeptTo(Scene scene)
    {
        var kept = OffTheStage(scene).ToList() is { Count: > 0 } off ? off.Aggregate(scene, (held, id) => held.Without(id)) : scene;
        return kept.Furnishings.Exists(item => item.Collides)
            ? kept with { Furnishings = kept.Furnishings.ConvertAll(item => item.Collides ? item with { Collides = false } : item) }
            : kept;
    }

    public ImmutableList<Zone> KeptTo(ImmutableList<Zone> zones)
    {
        var site = this;
        return zones.Exists(zone => !site.Holds(zone.Centre)) ? zones.RemoveAll(zone => !site.Holds(zone.Centre)) : zones;
    }

    public string? WhyOverBudget(Scene scene) =>
        Budget.WhyNotAdmitted(scene.Furnishings.Count, scene.Lights.Count, scene.Effects.Count, scene.Zones.Count);

    // An edit may tidy a stage that holds more than its size allows, never add to it.
    public bool Admits(Scene before, Scene after)
    {
        var budget = Budget;
        return Within(after.Furnishings.Count, before.Furnishings.Count, budget.Furnishings)
            && Within(after.Lights.Count, before.Lights.Count, budget.Lights)
            && Within(after.Effects.Count, before.Effects.Count, budget.Effects)
            && Within(after.Zones.Count, before.Zones.Count, budget.Zones);
    }

    private static bool Within(int after, int before, int most) => after <= most || after <= before;
}
