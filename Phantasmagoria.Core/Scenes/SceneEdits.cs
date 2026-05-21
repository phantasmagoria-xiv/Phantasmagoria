using System.Numerics;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

public static class SceneEdits
{
    public static bool Contains(this Scene scene, Guid id) =>
        scene.Furnishings.Any(item => item.Id == id)
        || scene.Lights.Any(item => item.Id == id)
        || scene.Effects.Any(item => item.Id == id)
        || scene.Zones.Any(item => item.Id == id);

    public static Scene Without(this Scene scene, Guid id) => scene with
    {
        Furnishings = scene.Furnishings.RemoveAll(item => item.Id == id),
        Lights = scene.Lights.RemoveAll(item => item.Id == id),
        Effects = scene.Effects.RemoveAll(item => item.Id == id),
        Zones = scene.Zones.RemoveAll(item => item.Id == id),
    };

    public static Placement? PlacementOf(this Scene scene, Guid id)
    {
        if (scene.Furnishings.Find(item => item.Id == id) is { } furnishing)
        {
            return furnishing.Placement;
        }

        if (scene.Lights.Find(item => item.Id == id) is { } light)
        {
            return Placement.At(light.Position) with { Rotation = light.Aim };
        }

        if (scene.Zones.Find(item => item.Id == id) is { } zone)
        {
            return zone.Placement();
        }

        return scene.Effects.Find(item => item.Id == id) is { } effect ? Placement.At(effect.Position) : null;
    }

    public static Scene Placed(this Scene scene, Guid id, Placement placement) => scene with
    {
        Furnishings = scene.Furnishings.ConvertAll(item => item.Id == id ? item with { Placement = placement } : item),
        Lights = scene.Lights.ConvertAll(item => item.Id == id ? item with { Position = placement.Position, Rotation = placement.Rotation } : item),
        Effects = scene.Effects.ConvertAll(item => item.Id == id ? item with { Position = placement.Position } : item),
        Zones = scene.Zones.ConvertAll(item => item.Id == id ? item.Placed(placement) : item),
    };

    public static Scene WithCopyOf(this Scene scene, Guid id, Guid copyId, Vector3 offset)
    {
        if (scene.Furnishings.Find(item => item.Id == id) is { } furnishing)
        {
            var moved = furnishing.Placement with { Position = furnishing.Placement.Position + offset };
            return scene with { Furnishings = scene.Furnishings.Add(furnishing with { Id = copyId, Placement = moved }) };
        }

        if (scene.Lights.Find(item => item.Id == id) is { } light)
        {
            return scene with { Lights = scene.Lights.Add(light with { Id = copyId, Position = light.Position + offset }) };
        }

        if (scene.Effects.Find(item => item.Id == id) is { } effect)
        {
            return scene with { Effects = scene.Effects.Add(effect with { Id = copyId, Position = effect.Position + offset }) };
        }

        if (scene.Zones.Find(item => item.Id == id) is { } zone)
        {
            return scene with { Zones = scene.Zones.Add(zone with { Id = copyId, Centre = zone.Centre + offset }) };
        }

        return scene;
    }

    public static Scene WithCopiesAt(this Scene scene, Guid id, IReadOnlyList<(Guid Id, Placement Spot)> copies)
    {
        if (scene.Furnishings.Find(item => item.Id == id) is { } furnishing)
        {
            return scene with { Furnishings = scene.Furnishings.AddRange(copies.Select(copy => furnishing with { Id = copy.Id, Placement = copy.Spot })) };
        }

        if (scene.Lights.Find(item => item.Id == id) is { } light)
        {
            // A light that was never turned stays unturned, so it keeps following the default aim.
            Quaternion? AimAt(Placement spot) => spot.Rotation == light.Aim ? light.Rotation : spot.Rotation;
            return scene with
            {
                Lights = scene.Lights.AddRange(copies.Select(copy => light with { Id = copy.Id, Position = copy.Spot.Position, Rotation = AimAt(copy.Spot) })),
            };
        }

        if (scene.Effects.Find(item => item.Id == id) is { } effect)
        {
            return scene with { Effects = scene.Effects.AddRange(copies.Select(copy => effect with { Id = copy.Id, Position = copy.Spot.Position })) };
        }

        return scene;
    }
}
