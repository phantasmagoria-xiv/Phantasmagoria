using System.Numerics;

namespace Phantasmagoria.Core.Scenes;

public static class SceneGroups
{
    public static IReadOnlyList<string> Groups(this Scene scene) =>
    [
        .. scene.Furnishings.Select(item => item.Group)
            .Concat(scene.Lights.Select(item => item.Group))
            .Concat(scene.Effects.Select(item => item.Group))
            .Concat(scene.Zones.Select(item => item.Group))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase),
    ];

    public static string? GroupOf(this Scene scene, Guid id) =>
        scene.Furnishings.Find(item => item.Id == id)?.Group
        ?? scene.Lights.Find(item => item.Id == id)?.Group
        ?? scene.Effects.Find(item => item.Id == id)?.Group
        ?? scene.Zones.Find(item => item.Id == id)?.Group;

    // The one group all of these items are in, when there is one.
    public static string? GroupSharedBy(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var chosen = scene.Only(ids);
        var groups = chosen.Furnishings.Select(item => item.Group)
            .Concat(chosen.Lights.Select(item => item.Group))
            .Concat(chosen.Effects.Select(item => item.Group))
            .Concat(chosen.Zones.Select(item => item.Group))
            .Distinct()
            .Take(2)
            .ToArray();
        return groups is [{ } only] ? only : null;
    }

    public static IReadOnlySet<Guid> MembersOf(this Scene scene, string group) =>
        scene.Furnishings.Where(item => item.Group == group).Select(item => item.Id)
            .Concat(scene.Lights.Where(item => item.Group == group).Select(item => item.Id))
            .Concat(scene.Effects.Where(item => item.Group == group).Select(item => item.Id))
            .Concat(scene.Zones.Where(item => item.Group == group).Select(item => item.Id))
            .ToHashSet();

    public static Scene Grouped(this Scene scene, IReadOnlySet<Guid> ids, string? group)
    {
        var label = GroupPath.Clean(group);
        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id) ? item with { Group = label } : item),
            Lights = scene.Lights.ConvertAll(item => ids.Contains(item.Id) ? item with { Group = label } : item),
            Effects = scene.Effects.ConvertAll(item => ids.Contains(item.Id) ? item with { Group = label } : item),
            Zones = scene.Zones.ConvertAll(item => ids.Contains(item.Id) ? item with { Group = label } : item),
        };
    }

    public static Vector3? CentreOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var positions = scene.PositionsOf(ids);
        return positions.Count == 0 ? null : positions.Aggregate(Vector3.Zero, (sum, position) => sum + position) / positions.Count;
    }

    // A ball holding every item, padded since each item has some size of its own.
    public static (Vector3 Centre, float Radius)? SphereAround(this Scene scene, IReadOnlySet<Guid> ids, float padding = 1f)
    {
        var positions = scene.PositionsOf(ids);
        if (positions.Count == 0)
        {
            return null;
        }

        var (lowest, highest) = (positions.Aggregate(Vector3.Min), positions.Aggregate(Vector3.Max));
        return ((lowest + highest) / 2f, Vector3.Distance(lowest, highest) / 2f + padding);
    }

    // Where an arrangement stands: the middle of its footprint, at the height of its lowest item.
    public static Vector3? FootingOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var positions = scene.PositionsOf(ids);
        if (positions.Count == 0)
        {
            return null;
        }

        var lowest = positions.Aggregate(Vector3.Min);
        var highest = positions.Aggregate(Vector3.Max);
        return new Vector3((lowest.X + highest.X) / 2f, lowest.Y, (lowest.Z + highest.Z) / 2f);
    }

    public static Scene Moved(this Scene scene, IReadOnlySet<Guid> ids, Vector3 offset) => scene with
    {
        Furnishings = scene.Furnishings.ConvertAll(item =>
            ids.Contains(item.Id) ? item with { Placement = item.Placement with { Position = item.Placement.Position + offset } } : item),
        Lights = scene.Lights.ConvertAll(item => ids.Contains(item.Id) ? item with { Position = item.Position + offset } : item),
        Effects = scene.Effects.ConvertAll(item => ids.Contains(item.Id) ? item with { Position = item.Position + offset } : item),
        Zones = scene.Zones.ConvertAll(item => ids.Contains(item.Id) ? item with { Centre = item.Centre + offset } : item),
    };

    public static Scene Turned(this Scene scene, IReadOnlySet<Guid> ids, Vector3 pivot, Quaternion turn)
    {
        Vector3 Swung(Vector3 position) => pivot + Vector3.Transform(position - pivot, turn);
        Quaternion Facing(Quaternion rotation) => Quaternion.Normalize(turn * rotation);

        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id)
                ? item with { Placement = item.Placement with { Position = Swung(item.Placement.Position), Rotation = Facing(item.Placement.Rotation) }, Motion = item.Motion?.Turned(turn) }
                : item),
            Lights = scene.Lights.ConvertAll(item => ids.Contains(item.Id)
                ? item with { Position = Swung(item.Position), Rotation = Facing(item.Aim), Motion = item.Motion?.Turned(turn) }
                : item),
            Effects = scene.Effects.ConvertAll(item => ids.Contains(item.Id) ? (item with { Position = Swung(item.Position), Motion = item.Motion?.Turned(turn) }).Facing(Facing(item.Turn)) : item),
            Zones = scene.Zones.ConvertAll(item => ids.Contains(item.Id)
                ? item with { Centre = Swung(item.Centre), TurnRadians = Environment.Zone.TurnOf(Facing(item.Turn)) }
                : item),
        };
    }

    private static IReadOnlyList<Vector3> PositionsOf(this Scene scene, IReadOnlySet<Guid> ids) =>
    [
        .. scene.Furnishings.Where(item => ids.Contains(item.Id)).Select(item => item.Placement.Position),
        .. scene.Lights.Where(item => ids.Contains(item.Id)).Select(item => item.Position),
        .. scene.Effects.Where(item => ids.Contains(item.Id)).Select(item => item.Position),
        .. scene.Zones.Where(item => ids.Contains(item.Id)).Select(item => item.Centre),
    ];
}
