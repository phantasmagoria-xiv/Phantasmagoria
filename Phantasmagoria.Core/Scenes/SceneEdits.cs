using System.Numerics;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

public static class SceneEdits
{
    public static bool Contains(this Scene scene, Guid id) =>
        scene.Furnishings.Any(item => item.Id == id)
        || scene.Lights.Any(item => item.Id == id)
        || scene.Effects.Any(item => item.Id == id);

    public static Scene Without(this Scene scene, Guid id) => scene with
    {
        Furnishings = scene.Furnishings.RemoveAll(item => item.Id == id),
        Lights = scene.Lights.RemoveAll(item => item.Id == id),
        Effects = scene.Effects.RemoveAll(item => item.Id == id),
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

        return scene.Effects.Find(item => item.Id == id) is { } effect ? Placement.At(effect.Position) : null;
    }

    public static Scene Placed(this Scene scene, Guid id, Placement placement) => scene with
    {
        Furnishings = scene.Furnishings.ConvertAll(item => item.Id == id ? item with { Placement = placement } : item),
        Lights = scene.Lights.ConvertAll(item => item.Id == id ? item with { Position = placement.Position, Rotation = placement.Rotation } : item),
        Effects = scene.Effects.ConvertAll(item => item.Id == id ? item with { Position = placement.Position } : item),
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

        return scene;
    }
}
