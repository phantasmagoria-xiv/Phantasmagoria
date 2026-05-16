using System.Numerics;

namespace Phantasmagoria.Core.Studio;

public enum AlignAxis
{
    X,
    Z,
}

// What dropping items to the floor came to: where those that have to move should stand, and how many had no ground under them.
public sealed record Drop(IReadOnlyDictionary<Guid, Vector3> Moves, int WithoutGround)
{
    public string Said => (Moves.Count, WithoutGround) switch
    {
        (0, 0) => "Already on the floor.",
        (0, 1) => "No floor was found under it, so it stayed where it is.",
        (0, _) => "No floor was found under them, so they stayed where they are.",
        (_, 0) => "Dropped to the floor.",
        (_, 1) => "Dropped to the floor. 1 item had no floor under it and stayed where it is.",
        _ => $"Dropped to the floor. {WithoutGround} items had no floor under them and stayed where they are.",
    };
}

// Lining items up. Each answers with where the items that have to move should stand. An item already in place is left out.
public static class Arranging
{
    public const float FarthestDrop = 50f;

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

    // Each item is set down on the ground under it. One with no ground under it, or none nearer than the farthest drop, stays where it is.
    public static Drop Dropped(IReadOnlyList<(Guid Id, Vector3 Position)> items, Func<Vector3, float?> groundUnder)
    {
        var grounded = new List<(Guid Id, Vector3 Position)>();
        var landings = new Dictionary<Guid, float>();
        foreach (var item in items)
        {
            if (groundUnder(item.Position) is { } ground && float.IsFinite(ground) && item.Position.Y - ground <= FarthestDrop)
            {
                grounded.Add(item);
                landings[item.Id] = ground;
            }
        }

        return new Drop(Moves(grounded, item => item.Position with { Y = landings[item.Id] }), items.Count - grounded.Count);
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
