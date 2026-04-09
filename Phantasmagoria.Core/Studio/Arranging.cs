using System.Numerics;

namespace Phantasmagoria.Core.Studio;

public enum AlignAxis
{
    X,
    Z,
}

// Lining items up. Each answers with where the items that have to move should stand. An item already in place is left out.
public static class Arranging
{
    private const float Close = 0.0005f;
    private static readonly IReadOnlyDictionary<Guid, Vector3> Nothing = new Dictionary<Guid, Vector3>();

    // Every item takes the anchor's place along one axis and keeps the rest of where it stands.
    public static IReadOnlyDictionary<Guid, Vector3> Aligned(IReadOnlyList<(Guid Id, Vector3 Position)> items, Guid anchor, AlignAxis axis)
    {
        var index = IndexOf(items, anchor);
        if (index < 0)
        {
            return Nothing;
        }

        var wanted = Along(items[index].Position, axis);
        return Moves(items, item => With(item.Position, axis, wanted));
    }

    // Spaced evenly between the two furthest apart, along whichever of X and Z they are spread wider.
    public static IReadOnlyDictionary<Guid, Vector3> Distributed(IReadOnlyList<(Guid Id, Vector3 Position)> items)
    {
        if (items.Count < 3)
        {
            return Nothing;
        }

        var axis = WiderAxisOf(items);
        var inOrder = items.OrderBy(item => Along(item.Position, axis)).ToArray();
        var (first, last) = (Along(inOrder[0].Position, axis), Along(inOrder[^1].Position, axis));
        var step = (last - first) / (inOrder.Length - 1);
        var places = inOrder.Select((item, index) => (item.Id, Position: With(item.Position, axis, first + step * index))).ToDictionary(item => item.Id, item => item.Position);
        return Moves(items, item => places[item.Id]);
    }

    public static AlignAxis WiderAxisOf(IReadOnlyList<(Guid Id, Vector3 Position)> items)
    {
        if (items.Count == 0)
        {
            return AlignAxis.X;
        }

        var lowest = items.Select(item => item.Position).Aggregate(Vector3.Min);
        var highest = items.Select(item => item.Position).Aggregate(Vector3.Max);
        return highest.Z - lowest.Z > highest.X - lowest.X ? AlignAxis.Z : AlignAxis.X;
    }

    // Each item is set down at the floor's height. Several items with no floor given come down to the lowest of them.
    public static IReadOnlyDictionary<Guid, Vector3> Dropped(IReadOnlyList<(Guid Id, Vector3 Position)> items, float? floor = null)
    {
        if (items.Count == 0 || (floor is null && items.Count < 2))
        {
            return Nothing;
        }

        var height = floor ?? items.Min(item => item.Position.Y);
        return Moves(items, item => item.Position with { Y = height });
    }

    private static IReadOnlyDictionary<Guid, Vector3> Moves(IReadOnlyList<(Guid Id, Vector3 Position)> items, Func<(Guid Id, Vector3 Position), Vector3> place) =>
        items
            .Select(item => (item.Id, From: item.Position, To: place(item)))
            .Where(move => Vector3.Distance(move.From, move.To) > Close)
            .ToDictionary(move => move.Id, move => move.To);

    private static int IndexOf(IReadOnlyList<(Guid Id, Vector3 Position)> items, Guid id)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    private static float Along(Vector3 position, AlignAxis axis) => axis == AlignAxis.X ? position.X : position.Z;

    private static Vector3 With(Vector3 position, AlignAxis axis, float value) =>
        axis == AlignAxis.X ? position with { X = value } : position with { Z = value };
}
