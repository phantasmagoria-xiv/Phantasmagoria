using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Scenes;

// The small changes sent while a stage is edited live: what differs between two scenes, and a scene with such changes applied.
public static class SceneOps
{
    public static IReadOnlyList<Wire.Op> Between(Scene before, Scene after)
    {
        var from = TableauWire.ToWire(before);
        var to = TableauWire.ToWire(after);
        var ops = new List<Wire.Op>();

        if (!Equals(from.Environment, to.Environment))
        {
            ops.Add(new Wire.Op { SetEnvironment = to.Environment ?? new Wire.Environment() });
        }

        if (!Equals(from.Reach, to.Reach))
        {
            ops.Add(to.Reach is { } reach ? new Wire.Op { SetReach = reach } : new Wire.Op { ClearReach = true });
        }

        if (!Equals(from.Tempo, to.Tempo))
        {
            ops.Add(new Wire.Op { SetTempo = to.Tempo ?? new Wire.Tempo() });
        }

        var held = from.Entities.ToDictionary(entity => entity.Id);
        var kept = to.Entities.Select(entity => entity.Id).ToHashSet();
        ops.AddRange(from.Entities.Where(entity => !kept.Contains(entity.Id)).Select(entity => new Wire.Op { RemoveEntity = entity.Id }));
        ops.AddRange(to.Entities
            .Where(entity => !held.TryGetValue(entity.Id, out var earlier) || !earlier.Equals(entity))
            .Select(entity => new Wire.Op { PutEntity = entity }));
        ops.AddRange(Cues.CueOps.Between(from, to));
        return ops;
    }

    public static Scene Apply(Scene scene, IEnumerable<Wire.Op> ops) => ops.Aggregate(scene, Apply);

    private static Scene Apply(Scene scene, Wire.Op op)
    {
        var changed = op.KindCase switch
        {
            Wire.Op.KindOneofCase.PutEntity => With(scene, op.PutEntity),
            Wire.Op.KindOneofCase.RemoveEntity when op.RemoveEntity.Length == 16 => scene.Without(new Guid(op.RemoveEntity.Span, bigEndian: true)),
            Wire.Op.KindOneofCase.SetEnvironment => scene with { Environment = Read(new Wire.Tableau { Environment = op.SetEnvironment }).Environment },
            Wire.Op.KindOneofCase.SetReach => scene with { Reach = Read(new Wire.Tableau { Reach = op.SetReach }).Reach },
            Wire.Op.KindOneofCase.ClearReach => scene with { Reach = null },
            Wire.Op.KindOneofCase.SetTempo => scene with { Tempo = PerformanceWire.TempoFrom(op.SetTempo) },
            Wire.Op.KindOneofCase.PutCue or Wire.Op.KindOneofCase.RemoveCue => Cues.CueOps.Apply(scene, op),
            _ => scene,
        };

        return SceneBudget.Admits(changed) ? changed : scene;
    }

    private static Scene With(Scene scene, Wire.Entity entity)
    {
        var arrived = Read(new Wire.Tableau { Entities = { entity } });
        if (arrived.Furnishings.FirstOrDefault() is { } furnishing)
        {
            return scene.Furnishings.FindIndex(item => item.Id == furnishing.Id) is >= 0 and var index
                ? scene with { Furnishings = scene.Furnishings.SetItem(index, furnishing) }
                : scene.Without(furnishing.Id) with { Furnishings = scene.Furnishings.Add(furnishing) };
        }

        if (arrived.Lights.FirstOrDefault() is { } light)
        {
            return scene.Lights.FindIndex(item => item.Id == light.Id) is >= 0 and var index
                ? scene with { Lights = scene.Lights.SetItem(index, light) }
                : scene.Without(light.Id) with { Lights = scene.Lights.Add(light) };
        }

        if (arrived.Effects.FirstOrDefault() is { } effect)
        {
            return scene.Effects.FindIndex(item => item.Id == effect.Id) is >= 0 and var index
                ? scene with { Effects = scene.Effects.SetItem(index, effect) }
                : scene.Without(effect.Id) with { Effects = scene.Effects.Add(effect) };
        }

        return scene;
    }

    private static Scene Read(Wire.Tableau tableau) => TableauWire.FromWire(tableau);
}
