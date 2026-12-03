using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

// An open-world stage carries its anchor, which may move or change size while the player stands on it.
public readonly record struct ActiveStage(string Key, StageLocation Location, SiteAnchor? Site = null);

// A yard stays the active stage while the player is anywhere in its ward, so its dressing is seen from the street,
// unless the host lets go of it there. Stepping back onto its plot, or asking for it again from the street, takes it up.
// In the open world the stage is the Projection Anchor the player stands on, as the site tracker decides.
public sealed class StageFollower
{
    private bool takingUp;

    public ActiveStage? Active { get; private set; }

    // The yard let go of from its street, which can be taken up again while the player is still in its ward.
    public ActiveStage? LetGoOf { get; private set; }

    public void LetGo()
    {
        if (Active is { Location.Kind: StageKind.Yard } yard)
        {
            LetGoOf = yard;
        }
    }

    public void TakeUp() => takingUp = LetGoOf is not null;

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
        if (LetGoOf is { } gone && !location.IsInSameWardAs(gone.Location))
        {
            (LetGoOf, takingUp) = (null, false);
        }

        if (StageKey.For(location) is { } key)
        {
            if (LetGoOf?.Key == key)
            {
                (LetGoOf, takingUp) = (null, false);
            }

            return Active?.Key == key ? Active : new ActiveStage(key, location);
        }

        if (site is not null && location.Kind is StageKind.OpenWorld or StageKind.Ward)
        {
            return new ActiveStage(site.StageKey, location with { Kind = StageKind.Site }, site);
        }

        if (takingUp && LetGoOf is { } taken)
        {
            (LetGoOf, takingUp) = (null, false);
            return taken;
        }

        var stillInTheYardsWard =
            LetGoOf is null && Active is { Location.Kind: StageKind.Yard } yard && location.IsInSameWardAs(yard.Location);
        return stillInTheYardsWard ? Active : null;
    }
}
