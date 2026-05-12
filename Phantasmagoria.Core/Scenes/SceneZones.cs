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

    // As read from a file: what cannot be a zone is left out, and no two share an id.
    public static Scene WithZonesMadeSound(this Scene scene)
    {
        var sound = (scene.Zones ?? [])
            .Select(zone => zone?.WithinLimits())
            .OfType<Zone>()
            .DistinctBy(zone => zone.Id)
            .ToImmutableList();
        return scene.Zones is not null && sound.SequenceEqual(scene.Zones) ? scene : scene with { Zones = sound };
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
