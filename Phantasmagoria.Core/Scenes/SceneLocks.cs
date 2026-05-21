using System.Collections.Immutable;

namespace Phantasmagoria.Core.Scenes;

public sealed record LockedEdit(Scene Scene, int LeftAlone);

// Locked items come through every edit exactly as they stood: not moved, changed, regrouped or removed.
public static class SceneLocks
{
    // The edit as it may be made, and how many locked items it would otherwise have changed.
    // An edit that only touched locked items gives the scene back as it was.
    public static LockedEdit KeepingLocked(this Scene before, Scene after, IReadOnlySet<Guid> locked)
    {
        if (locked.Count == 0 || ReferenceEquals(before, after))
        {
            return new LockedEdit(after, 0);
        }

        var leftAlone = 0;
        var kept = after with
        {
            Furnishings = Kept(before.Furnishings, after.Furnishings, item => item.Id, locked, ref leftAlone),
            Lights = Kept(before.Lights, after.Lights, item => item.Id, locked, ref leftAlone),
            Effects = Kept(before.Effects, after.Effects, item => item.Id, locked, ref leftAlone),
            Zones = Kept(before.Zones, after.Zones, item => item.Id, locked, ref leftAlone),
        };
        return leftAlone == 0 ? new LockedEdit(after, 0) : new LockedEdit(kept == before ? before : kept, leftAlone);
    }

    private static ImmutableList<T> Kept<T>(ImmutableList<T> before, ImmutableList<T> after, Func<T, Guid> idOf, IReadOnlySet<Guid> locked, ref int leftAlone)
        where T : class
    {
        if (ReferenceEquals(before, after) || !before.Exists(item => locked.Contains(idOf(item))))
        {
            return after;
        }

        var places = new Dictionary<Guid, int>(after.Count);
        for (var place = 0; place < after.Count; place++)
        {
            places[idOf(after[place])] = place;
        }

        var kept = after.ToBuilder();
        var gone = new List<(int Place, T Item)>();
        var asked = leftAlone;
        for (var place = 0; place < before.Count; place++)
        {
            var item = before[place];
            if (!locked.Contains(idOf(item)))
            {
                continue;
            }

            if (!places.TryGetValue(idOf(item), out var now))
            {
                gone.Add((place, item));
            }
            else if (!item.Equals(kept[now]))
            {
                kept[now] = item;
                leftAlone++;
            }
        }

        foreach (var (place, item) in gone)
        {
            kept.Insert(Math.Min(place, kept.Count), item);
            leftAlone++;
        }

        return leftAlone == asked ? after : kept.SequenceEqual(before) ? before : kept.ToImmutable();
    }
}
