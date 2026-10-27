using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Scenes;

public static class ScenePerformance
{
    // Lightning flashes the whole sky, so a weather that strikes counts as flashing wherever it is laid on.
    public static bool UsesFlashing(this Scene scene) =>
        scene.Lights.Any(light => light.Animation.Flashes)
        || scene.Environment.WeatherEffects is { Flashes: true }
        || scene.Zones.Exists(zone => zone.Look.WeatherEffects is { Flashes: true });

    public static int MovingFurnishings(this Scene scene) => scene.Furnishings.Count(item => item.Motion is not null);

    public static Motion? MotionOf(this Scene scene, Guid id) =>
        scene.Furnishings.Find(item => item.Id == id)?.Motion
        ?? scene.Lights.Find(item => item.Id == id)?.Motion
        ?? scene.Effects.Find(item => item.Id == id)?.Motion;

    // What a file edited by hand holds of tempo, motion and the newer animations is brought within what may be played.
    public static Scene WithPerformanceMadeSound(this Scene scene)
    {
        static LightAnimation Sound(LightAnimation read) =>
            read == new LightAnimation(read.Kind, read.CyclesPerSecond, read.Depth) && read.Kind <= LightAnimationKind.ColourCycle
                ? read
                : LightAnimation.Sound(read, LightChoreography.FastestColourCycle);

        return scene with
        {
            Tempo = scene.Tempo is { } tempo ? Tempo.Sound(tempo.BeatsPerMinute, tempo.AnchorMs, tempo.BeatsPerBar) : null,
            Furnishings = scene.Furnishings.ConvertAll(item => item.Motion is null ? item : item with { Motion = Motion.Sound(item.Motion) }),
            Lights = scene.Lights.ConvertAll(item => item with { Animation = Sound(item.Animation), Motion = Motion.Sound(item.Motion) }),
            Effects = scene.Effects.ConvertAll(item => item.Motion is null ? item : item with { Motion = Motion.Sound(item.Motion) }),
        };
    }

    public static Scene Animated(this Scene scene, IReadOnlySet<Guid> ids, LightAnimation animation) =>
        scene with { Lights = scene.Lights.ConvertAll(light => ids.Contains(light.Id) ? light with { Animation = animation } : light) };

    public static Scene Moving(this Scene scene, IReadOnlySet<Guid> ids, Motion? motion)
    {
        var sound = Motion.Sound(motion);
        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => ids.Contains(item.Id) ? item with { Motion = sound } : item),
            Lights = scene.Lights.ConvertAll(item => ids.Contains(item.Id) ? item with { Motion = sound } : item),
            Effects = scene.Effects.ConvertAll(item => ids.Contains(item.Id) ? item with { Motion = sound } : item),
        };
    }

    // Spreads the items evenly along the motion they share, in the order given, so a ring of lanterns circles evenly.
    public static Scene SpreadAlongTheirMotion(this Scene scene, IReadOnlyList<Guid> ids)
    {
        var turns = Enumerable.Range(0, ids.Count).ToDictionary(index => ids[index], index => (float)index / ids.Count);
        Motion? Spread(Guid id, Motion? motion) => motion is not null && turns.TryGetValue(id, out var phase) ? motion with { Phase = phase } : motion;

        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => item with { Motion = Spread(item.Id, item.Motion) }),
            Lights = scene.Lights.ConvertAll(item => item with { Motion = Spread(item.Id, item.Motion) }),
            Effects = scene.Effects.ConvertAll(item => item with { Motion = Spread(item.Id, item.Motion) }),
        };
    }
}
