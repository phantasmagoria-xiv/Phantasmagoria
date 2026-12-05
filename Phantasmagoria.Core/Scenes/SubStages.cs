using System.Numerics;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Scenes;

// Which zones' own content this player is shown. Each player's plugin decides by where that player stands, as it does
// for a zone's look: the content is let in as they step inside the zone's shape and shut out once they are half a yalm
// beyond it, so someone standing on the edge does not see it flicker. It then grows or fades in and out over a moment.
// A zone switched off by its strength shows nothing. Content on the main stage is always shown. Content of a zone
// the scene does not hold, as when the zone is hidden while editing, is not.
// Standing somewhere new changes numbers already held, so it can be done every frame.
public sealed class SubStages
{
    public const float LeftPastTheEdge = 0.5f;

    public static readonly TimeSpan Fade = TimeSpan.FromSeconds(0.7);

    private static readonly IReadOnlySet<Guid> NoneShownAnyway = new HashSet<Guid>();

    private sealed class Standing
    {
        public bool Inside;
        public bool IsLetIn;
        public float Presence;
    }

    private readonly Dictionary<Guid, Standing> zones = [];
    private readonly HashSet<Guid> stillHere = [];
    private readonly List<Guid> gone = [];

    // Counts every change to how present any zone's content is. A stage looks at its zoned items again only when it moves.
    public int Changes { get; private set; }

    // Counts every time any zone's content is let in or shut out, which is all that matters to what cannot fade.
    public int Switches { get; private set; }

    public static bool IsInside(Zone zone, Vector3 position, bool wasInside) =>
        zone.Strength > 0f && zone.DistanceOutside(position) <= (wasInside ? LeftPastTheEdge : 0f);

    public bool IsLetIn(Guid? zone) => zone is not { } id || (zones.TryGetValue(id, out var standing) && standing.IsLetIn);

    // Whether the player stands in the zone, leaving aside whatever the editor asked to see.
    public bool IsStoodIn(Guid zone) => zones.TryGetValue(zone, out var standing) && standing.Inside;

    // From 0, not shown at all, to 1, wholly there, eased at both ends.
    public float PresenceOf(Guid? zone)
    {
        if (zone is not { } id)
        {
            return 1f;
        }

        if (!zones.TryGetValue(id, out var standing))
        {
            return 0f;
        }

        var presence = standing.Presence;
        return presence * presence * (3f - 2f * presence);
    }

    // Zones shown anyway are those the editor asked to see wherever they stand. A zone met for the first time starts
    // as it should be, so a scene opened while standing in a zone does not fade its content in a second time.
    public void StandAt(IReadOnlyList<Zone> scene, Vector3? position, TimeSpan elapsed, IReadOnlySet<Guid>? shownAnyway = null)
    {
        shownAnyway ??= NoneShownAnyway;
        var step = elapsed > TimeSpan.Zero ? (float)(elapsed / Fade) : 0f;
        stillHere.Clear();
        foreach (var zone in scene)
        {
            stillHere.Add(zone.Id);
            var isKnown = zones.TryGetValue(zone.Id, out var standing);
            var inside = position is { } at && IsInside(zone, at, isKnown && standing!.Inside);
            var isLetIn = inside || shownAnyway.Contains(zone.Id);
            if (!isKnown)
            {
                zones[zone.Id] = new Standing { Inside = inside, IsLetIn = isLetIn, Presence = isLetIn ? 1f : 0f };
                (Changes, Switches) = (Changes + 1, Switches + 1);
                continue;
            }

            standing!.Inside = inside;
            if (standing.IsLetIn != isLetIn)
            {
                standing.IsLetIn = isLetIn;
                Switches++;
            }

            var presence = Math.Clamp(standing.Presence + (isLetIn ? step : -step), 0f, 1f);
            if (presence != standing.Presence)
            {
                standing.Presence = presence;
                Changes++;
            }
        }

        if (zones.Count == stillHere.Count)
        {
            return;
        }

        gone.Clear();
        gone.AddRange(zones.Keys.Where(id => !stillHere.Contains(id)));
        foreach (var id in gone)
        {
            zones.Remove(id);
        }

        (Changes, Switches) = (Changes + 1, Switches + 1);
    }
}
