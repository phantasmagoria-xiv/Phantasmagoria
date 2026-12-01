using System.Numerics;

namespace Phantasmagoria.Core.Stages;

// Which open-world stages are near the player and which one is theirs. A stage is taken up once the player is within its
// notice ring, so the Playbill asks before they arrive, and kept until they are a little past the ring, so walking along
// it doesn't flicker it in and out. Stepping inside another anchor's outline moves to that one.
public sealed class SiteTracker
{
    public SiteAnchor? Active { get; private set; }

    public IReadOnlyList<SiteAnchor> Nearby { get; private set; } = [];

    // True when the stage stood on changed.
    public bool Follow(IReadOnlyList<SiteAnchor> known, StageLocation location, int instance, Vector3? position)
    {
        var here = position is not null ? known.Where(site => site.StandsIn(location, instance)).ToList() : [];
        Nearby = position is { } at
            ? [.. here.Where(site => site.IsNoticedAt(at)).OrderBy(site => -site.InsideBy(at))]
            : [];

        var next = Choose(here, position);
        if (next == Active)
        {
            return false;
        }

        var changed = next?.Id != Active?.Id;
        Active = next;
        return changed;
    }

    public void Forget() => (Active, Nearby) = (null, []);

    private SiteAnchor? Choose(List<SiteAnchor> here, Vector3? position)
    {
        if (position is not { } feet)
        {
            return null;
        }

        var steppedOnto = Deepest(here.Where(site => site.IsEnteredAt(feet)), feet);

        // The same anchor, perhaps moved or resized meanwhile, holds the player until they have left it.
        if (Active is { } held && here.Find(site => site.Id == held.Id) is { } still && !still.IsLeftAt(feet) && (steppedOnto is null || steppedOnto.Id == still.Id))
        {
            return still;
        }

        return steppedOnto ?? Deepest(here.Where(site => site.IsNoticedAt(feet)), feet);
    }

    private static SiteAnchor? Deepest(IEnumerable<SiteAnchor> sites, Vector3 feet) => sites.OrderByDescending(site => site.InsideBy(feet)).FirstOrDefault();
}
