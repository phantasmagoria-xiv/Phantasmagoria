using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Net;

namespace Phantasmagoria.Interop.Furnishing;

// The box each furnishing is clicked by in the world. A housing item's is read from the models its shared group
// places, scenery's and a group model's from the model, and a picture's or a sign's is its panel. Game files are read
// away from the frame, once a model. Until one is read its item has no box and takes no click.
internal sealed class FurnishingBounds(IDataManager data, SceneryCatalogue scenery, ModelCache models, SignPanels signs, IPluginLog log)
{
    private const float PanelDepth = 0.04f;
    private const int DeepestGroup = 4;

    private readonly ConcurrentDictionary<string, Task<(Vector3 Min, Vector3 Max)?>> read = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector3 Min, Vector3 Max)> made = new(StringComparer.Ordinal);

    // The viewer is where the camera stands, which a sign that faces its viewer turns to.
    public PickBox? Of(SceneFurnishing item, Vector3 viewer, bool isLocked)
    {
        var model = item.Model;
        if (model.IsPoster || model.IsText)
        {
            return PanelOf(item, viewer, isLocked);
        }

        var bounds = model.IsMade ? MadeBoundsOf(model.Shape)
            : model.IsScenery ? model.ScenePath is { } path ? Read(path, () => scenery.BoundsOf(path)) : null
            : model.IsHousingItem ? Read(model.SharedGroupPath, () => GroupBounds(model.SharedGroupPath, 0))
            : null;
        return bounds is var (min, max) ? new PickBox(item.Id, min, max, item.Placement, isLocked) : null;
    }

    // A panel stands on the middle of its foot, as wide and as tall as its scale says, and a sign as its words make it.
    private PickBox PanelOf(SceneFurnishing item, Vector3 viewer, bool isLocked)
    {
        var at = item.Placement;
        var size = new Vector2(at.Scale.X, at.Scale.Y) * (item.Model.Text is { } sign ? signs.YalmsOf(sign) ?? Vector2.One : Vector2.One);
        if (item.Model.Text is { FacesViewer: true } && viewer - at.Position is { } toward && (toward.X * toward.X) + (toward.Z * toward.Z) > 1e-4f)
        {
            at = at with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(toward.X, toward.Z)) };
        }

        return new PickBox(item.Id, new Vector3(-0.5f, 0f, -PanelDepth), new Vector3(0.5f, 1f, PanelDepth), at with { Scale = new Vector3(size.X, size.Y, 1f) }, isLocked);
    }

    private (Vector3 Min, Vector3 Max)? MadeBoundsOf(string? shape)
    {
        if (shape is null)
        {
            return null;
        }

        if (!made.TryGetValue(shape, out var bounds) && models.ShapeOf(shape) is { } known)
        {
            made[shape] = bounds = known.Bounds();
        }

        return made.ContainsKey(shape) ? bounds : null;
    }

    private (Vector3 Min, Vector3 Max)? Read(string path, Func<(Vector3 Min, Vector3 Max)?> reading)
    {
        var task = read.GetOrAdd(path, _ => Task.Run(() =>
        {
            try
            {
                return reading();
            }
            catch (Exception failure)
            {
                log.Debug(failure, "The bounds of {Path} could not be read", path);
                return null;
            }
        }));
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    // Everything the group places, each model's box carried to where the group puts it.
    private (Vector3 Min, Vector3 Max)? GroupBounds(string path, int depth)
    {
        var placed = data.GetFile<SgbFile>(path)?.LayerGroups.SelectMany(group => group.Layers).SelectMany(layer => layer.InstanceObjects) ?? [];
        (Vector3 Min, Vector3 Max)? whole = null;
        foreach (var instance in placed)
        {
            var part = instance.Object switch
            {
                LayerCommon.BGInstanceObject model when model.AssetPath is { Length: > 0 } asset => scenery.BoundsOf(asset),
                LayerCommon.SharedGroupInstanceObject group when depth < DeepestGroup && group.AssetPath is { Length: > 0 } inner => GroupBounds(inner, depth + 1),
                _ => null,
            };
            if (part is not var (min, max))
            {
                continue;
            }

            var (translation, rotation, scale) = (instance.Transform.Translation, instance.Transform.Rotation, instance.Transform.Scale);
            var standing = new Placement(
                new Vector3(translation.X, translation.Y, translation.Z),
                Quaternion.CreateFromYawPitchRoll(rotation.Y, rotation.X, rotation.Z),
                new Vector3(scale.X, scale.Y, scale.Z));
            foreach (var corner in new PickBox(Guid.Empty, min, max, standing).Corners())
            {
                whole = whole is var (low, high) ? (Vector3.Min(low, corner), Vector3.Max(high, corner)) : (corner, corner);
            }
        }

        return whole;
    }
}
