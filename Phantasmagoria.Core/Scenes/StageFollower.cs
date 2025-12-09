using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

public readonly record struct ActiveStage(string Key, StageLocation Location);

// A yard stays the active stage while the player is anywhere in its ward, so its dressing is seen from the street.
public sealed class StageFollower
{
    public ActiveStage? Active { get; private set; }

    public bool Follow(StageLocation location)
    {
        var next = Resolve(location);
        if (next == Active)
        {
            return false;
        }

        Active = next;
        return true;
    }

    private ActiveStage? Resolve(StageLocation location)
    {
        if (StageKey.For(location) is { } key)
        {
            return Active?.Key == key ? Active : new ActiveStage(key, location);
        }

        var stillInTheYardsWard =
            Active is { Location.Kind: StageKind.Yard } yard && location.IsInSameWardAs(yard.Location);
        return stillInTheYardsWard ? Active : null;
    }
}
