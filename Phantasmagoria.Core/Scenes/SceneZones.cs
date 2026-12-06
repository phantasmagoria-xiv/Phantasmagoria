using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

// Zones as the scene keeps them: in the order they are laid on, each within what Lantern accepts.
public static class SceneZones
{
    public static Zone? ZoneWith(this Scene scene, Guid id) => scene.Zones.Find(zone => zone.Id == id);

    // Replaces the zone with this id where it lies, or lays a new one over the others.
    // A zone that could stand nowhere leaves the scene as it was.
    public static Scene WithZone(this Scene scene, Zone zone)
    {
        if (zone.WithinLimits() is not { } sound)
        {
            return scene;
        }

        var place = scene.Zones.FindIndex(held => held.Id == sound.Id);
        return scene with { Zones = place < 0 ? scene.Zones.Add(sound) : scene.Zones.SetItem(place, sound) };
    }

    public static Scene Rezoned(this Scene scene, Guid id, Func<Zone, Zone> change) =>
        scene.ZoneWith(id) is { } zone ? scene.WithZone(change(zone) with { Id = id }) : scene;

    // One place later in the order is one layer higher where zones overlap.
    public static Scene WithZoneMoved(this Scene scene, Guid id, int by)
    {
        var from = scene.Zones.FindIndex(zone => zone.Id == id);
        var to = Math.Clamp(from + by, 0, scene.Zones.Count - 1);
        return from < 0 || to == from ? scene : scene with { Zones = scene.Zones.RemoveAt(from).Insert(to, scene.Zones[from]) };
    }

    // As read from a file: what cannot be a zone is left out, and no two share an id. Content of a zone that is not there goes to the main stage.
    public static Scene WithZonesMadeSound(this Scene scene)
    {
        var sound = (scene.Zones ?? [])
            .Select(zone => zone?.WithinLimits())
            .OfType<Zone>()
            .DistinctBy(zone => zone.Id)
            .ToImmutableList();
        return (scene.Zones is not null && sound.SequenceEqual(scene.Zones) ? scene : scene with { Zones = sound }).Rehomed();
    }

    // The zone an item belongs to, or nothing for an item on the main stage.
    public static Guid? ZoneHolding(this Scene scene, Guid id) =>
        scene.Furnishings.Find(item => item.Id == id)?.Zone
        ?? scene.Lights.Find(item => item.Id == id)?.Zone
        ?? scene.Effects.Find(item => item.Id == id)?.Zone;

    // Every item that belongs to some zone, with the zone it belongs to.
    public static IReadOnlyDictionary<Guid, Guid> ZonedItems(this Scene scene)
    {
        var zoned = new Dictionary<Guid, Guid>();
        foreach (var (id, zone) in scene.Furnishings.Select(item => (item.Id, item.Zone))
            .Concat(scene.Lights.Select(item => (item.Id, item.Zone)))
            .Concat(scene.Effects.Select(item => (item.Id, item.Zone))))
        {
            if (zone is { } held)
            {
                zoned[id] = held;
            }
        }

        return zoned;
    }

    // What a zone shows, in the scene's own order: its furnishings, then its lights, then its effects.
    public static IReadOnlyList<Guid> ContentOf(this Scene scene, Guid zone) =>
    [
        .. scene.Furnishings.Where(item => item.Zone == zone).Select(item => item.Id),
        .. scene.Lights.Where(item => item.Zone == zone).Select(item => item.Id),
        .. scene.Effects.Where(item => item.Zone == zone).Select(item => item.Id),
    ];

    // Puts the items in the zone, or on the main stage when there is none. Zones belong to no zone,
    // and a zone the scene does not hold takes nothing.
    public static Scene InZone(this Scene scene, IReadOnlySet<Guid> ids, Guid? zone)
    {
        if (zone is { } id && scene.ZoneWith(id) is null)
        {
            return scene;
        }

        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id) && item.Zone != zone ? item with { Zone = zone } : item),
            Lights = scene.Lights.ConvertAll(item => ids.Contains(item.Id) && item.Zone != zone ? item with { Zone = zone } : item),
            Effects = scene.Effects.ConvertAll(item => ids.Contains(item.Id) && item.Zone != zone ? item with { Zone = zone } : item),
        };
    }

    // A zone taken away either takes its content with it or leaves it on the main stage.
    public static Scene WithoutZone(this Scene scene, Guid id, bool takingItsContent)
    {
        var content = scene.ContentOf(id).ToHashSet();
        var left = takingItsContent ? scene.Without(content) : scene.InZone(content, null);
        return left with { Zones = left.Zones.RemoveAll(zone => zone.Id == id) };
    }

    // Content of a zone the scene no longer holds goes to the main stage. The scene is handed back as it was when there is none.
    public static Scene Rehomed(this Scene scene)
    {
        var zones = scene.Zones.Select(zone => zone.Id).ToHashSet();
        bool IsStray(Guid? zone) => zone is { } id && !zones.Contains(id);
        if (!scene.Furnishings.Exists(item => IsStray(item.Zone)) && !scene.Lights.Exists(item => IsStray(item.Zone)) && !scene.Effects.Exists(item => IsStray(item.Zone)))
        {
            return scene;
        }

        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => IsStray(item.Zone) ? item with { Zone = null } : item),
            Lights = scene.Lights.ConvertAll(item => IsStray(item.Zone) ? item with { Zone = null } : item),
            Effects = scene.Effects.ConvertAll(item => IsStray(item.Zone) ? item with { Zone = null } : item),
        };
    }

    // A zone on the handle: where it is, how it is turned, and its extent as the scale.
    public static Placement Placement(this Zone zone) => new(zone.Centre, zone.Turn, zone.Extent);

    // A sphere has one radius, so of a scale pulled along one side it takes the side that was pulled.
    public static Zone Placed(this Zone zone, Placement placement)
    {
        var scale = Vector3.Abs(placement.Scale);
        var pulled = Vector3.Abs(scale - zone.Extent);
        var radius = pulled.X >= pulled.Y && pulled.X >= pulled.Z ? scale.X : pulled.Y >= pulled.Z ? scale.Y : scale.Z;
        var moved = zone with
        {
            Centre = placement.Position,
            TurnRadians = placement.Rotation == zone.Turn ? zone.TurnRadians : Zone.TurnOf(placement.Rotation),
            Extent = zone.Shape == ZoneShape.Sphere ? new Vector3(radius) : scale,
        };
        return moved.WithinLimits() is { } sound && sound != zone ? sound : zone;
    }
}
