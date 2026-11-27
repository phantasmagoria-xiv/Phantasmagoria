using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

// An open-world stage carries its anchor, which may move or change size while the player stands on it.
public readonly record struct ActiveStage(string Key, StageLocation Location, SiteAnchor? Site = null);

// A yard stays the active stage while the player is anywhere in its ward, so its dressing is seen from the street.
// In the open world the stage is the Projection Anchor the player stands on, as the site tracker decides.
public sealed class StageFollower
{
    public ActiveStage? Active { get; private set; }

    public bool Follow(StageLocation location, SiteAnchor? site = null)
    {
        var next = Resolve(location, site);
        if (next == Active)
        {
            return false;
        }

        // The same stage with its anchor moved or resized is still the stage being edited.
        var isTheSameStage = next is { } coming && Active is { } held && coming.Key == held.Key;
        Active = next;
        return !isTheSameStage;
    }

    private ActiveStage? Resolve(StageLocation location, SiteAnchor? site)
    {
        if (StageKey.For(location) is { } key)
        {
            return Active?.Key == key ? Active : new ActiveStage(key, location);
        }

        if (site is not null && location.Kind == StageKind.OpenWorld)
        {
            return new ActiveStage(site.StageKey, location with { Kind = StageKind.Site }, site);
        }

        var stillInTheYardsWard =
            Active is { Location.Kind: StageKind.Yard } yard && location.IsInSameWardAs(yard.Location);
        return stillInTheYardsWard ? Active : null;
    }
}
