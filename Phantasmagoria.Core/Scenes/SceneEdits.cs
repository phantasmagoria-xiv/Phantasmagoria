using System.Numerics;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

public static class SceneEdits
{
    private const float Unturned = 0.999999f;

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

        return scene.Effects.Find(item => item.Id == id) is { } effect ? new Placement(effect.Position, effect.Turn, effect.Drawn.Size) : null;
    }

    public static Scene Placed(this Scene scene, Guid id, Placement placement) => scene with
    {
        Furnishings = scene.Furnishings.ConvertAll(item => item.Id == id ? item with { Placement = placement } : item),
        Lights = scene.Lights.ConvertAll(item => item.Id == id ? item with { Position = placement.Position, Rotation = placement.Rotation } : item),
        Effects = scene.Effects.ConvertAll(item => item.Id == id ? item.PlacedAt(placement) : item),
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
            return scene with { Effects = scene.Effects.AddRange(copies.Select(copy => (effect with { Id = copy.Id, Position = copy.Spot.Position }).Facing(copy.Spot.Rotation))) };
        }

        return scene;
    }

    // A size along the effect's own sides is its look's size. The effect's other looks are kept.
    public static SceneEffect PlacedAt(this SceneEffect effect, Placement placement) =>
        (effect with { Position = placement.Position }).Facing(placement.Rotation).Looking(effect.Drawn with { Size = placement.Scale });

    // An effect left unturned, or drawn as the game draws it, stores none, so it is saved and sent as it was before it could be.
    public static SceneEffect Facing(this SceneEffect effect, Quaternion rotation) =>
        effect with { Rotation = MathF.Abs(Quaternion.Dot(rotation, Quaternion.Identity)) >= Unturned ? null : rotation };

    public static SceneEffect Looking(this SceneEffect effect, EffectLook look) =>
        effect with { Look = look.Clamped() is { IsPlain: false } kept ? kept : null };

    public static Scene Restyled(this Scene scene, IReadOnlySet<Guid> ids, Func<SceneEffect, SceneEffect> change) =>
        scene with { Effects = scene.Effects.ConvertAll(effect => ids.Contains(effect.Id) ? change(effect) : effect) };

    public static Scene Relooked(this Scene scene, IReadOnlySet<Guid> ids, Func<EffectLook, EffectLook> change) =>
        scene.Restyled(ids, effect => effect.Looking(change(effect.Drawn)));

    public static Scene Played(this Scene scene, IReadOnlySet<Guid> ids, EffectPlayback playback) =>
        scene.Restyled(ids, effect => effect with { Playback = playback });

    public static Scene Faced(this Scene scene, IReadOnlySet<Guid> ids, Quaternion rotation) =>
        scene.Restyled(ids, effect => effect.Facing(rotation));

    // Only what was changed between before and after is carried over, so effects edited together keep what sets them apart.
    public static EffectLook Carrying(this EffectLook target, EffectLook before, EffectLook after) => target with
    {
        Tint = after.Tint != before.Tint ? after.Tint : target.Tint,
        Recolour = after.Recolour != before.Recolour ? after.Recolour : target.Recolour,
        Opacity = after.Opacity != before.Opacity ? after.Opacity : target.Opacity,
        Size = after.Size != before.Size ? after.Size : target.Size,
        Speed = after.Speed != before.Speed ? after.Speed : target.Speed,
    };

    // The first of the chosen effects, and which of its settings the others do not share.
    public static EffectsChosen? EffectsOf(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var chosen = scene.Effects.Where(effect => ids.Contains(effect.Id)).ToArray();
        if (chosen.Length == 0)
        {
            return null;
        }

        var first = chosen[0];
        bool Differ<T>(Func<SceneEffect, T> part) => chosen.Any(effect => !EqualityComparer<T>.Default.Equals(part(effect), part(first)));
        return new EffectsChosen(
            first,
            chosen.Length,
            Differ(effect => effect.Drawn.Tint),
            Differ(effect => effect.Drawn.Opacity),
            Differ(effect => effect.Drawn.Size),
            Differ(effect => effect.Drawn.Speed),
            Differ(effect => effect.Turn),
            Differ(effect => effect.Playback))
        {
            AnyHasALook = chosen.Any(effect => !effect.Drawn.IsPlain),
            MixedRecolour = Differ(effect => effect.Drawn.Recolour),
        };
    }
}

public sealed record EffectsChosen(SceneEffect First, int Count, bool MixedTint, bool MixedOpacity, bool MixedSize, bool MixedSpeed, bool MixedTurn, bool MixedPlayback)
{
    public bool AnyHasALook { get; init; }

    public bool MixedRecolour { get; init; }
}
