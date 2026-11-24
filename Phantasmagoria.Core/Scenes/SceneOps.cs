using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Scenes;

// The small changes sent while a stage is edited live: what differs between two scenes, and a scene with such changes applied.
public static class SceneOps
{
    // The most changes Lantern takes in one live edit.
    public const int MostInOneLiveEdit = 512;

    public static IReadOnlyList<Wire.Op> Between(Scene before, Scene after)
    {
        var from = TableauWire.ToWire(before);
        var to = TableauWire.ToWire(after);
        var ops = new List<Wire.Op>();

        if (!Equals(from.Environment, to.Environment))
        {
            ops.Add(new Wire.Op { SetEnvironment = to.Environment ?? new Wire.Environment() });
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
        ops.AddRange(ZonesBetween(from, to));
        return ops;
    }

    // A zone is replaced where it lies and a new one is laid over the others, so an edit that leaves them in another
    // order than that takes every zone away and lays them again in the order wanted.
    private static IEnumerable<Wire.Op> ZonesBetween(Wire.Tableau from, Wire.Tableau to)
    {
        var wanted = to.Zones.Select(zone => zone.Id).ToList();
        var kept = wanted.ToHashSet();
        var held = from.Zones.ToDictionary(zone => zone.Id);
        var asLaid = from.Zones.Select(zone => zone.Id).Where(kept.Contains).Concat(wanted.Where(id => !held.ContainsKey(id)));
        if (!asLaid.SequenceEqual(wanted))
        {
            return from.Zones.Select(zone => new Wire.Op { RemoveZone = zone.Id }).Concat(to.Zones.Select(zone => new Wire.Op { PutZone = zone }));
        }

        return from.Zones.Where(zone => !kept.Contains(zone.Id)).Select(zone => new Wire.Op { RemoveZone = zone.Id })
            .Concat(to.Zones.Where(zone => !held.TryGetValue(zone.Id, out var earlier) || !earlier.Equals(zone)).Select(zone => new Wire.Op { PutZone = zone }));
    }

    // Changes too many for one live edit go a part at a time, what is taken away first, so the stage never holds more on the way.
    public static IReadOnlyList<Wire.Op> FirstLiveEdit(IReadOnlyList<Wire.Op> ops) =>
        ops.Count <= MostInOneLiveEdit ? ops : [.. ops.Where(IsRemoval).Concat(ops.Where(op => !IsRemoval(op))).Take(MostInOneLiveEdit)];

    private static bool IsRemoval(Wire.Op op) =>
        op.KindCase is Wire.Op.KindOneofCase.RemoveEntity or Wire.Op.KindOneofCase.RemoveCue or Wire.Op.KindOneofCase.RemoveZone;

    public static Scene Apply(Scene scene, IEnumerable<Wire.Op> ops) => ops.Aggregate(scene, Apply);

    private static Scene Apply(Scene scene, Wire.Op op)
    {
        var changed = op.KindCase switch
        {
            Wire.Op.KindOneofCase.PutEntity => With(scene, op.PutEntity),
            Wire.Op.KindOneofCase.RemoveEntity when op.RemoveEntity.Length == 16 => scene.Without(new Guid(op.RemoveEntity.Span, bigEndian: true)),
            Wire.Op.KindOneofCase.SetEnvironment => scene with { Environment = Read(new Wire.Tableau { Environment = op.SetEnvironment }).Environment },
            Wire.Op.KindOneofCase.SetTempo => scene with { Tempo = PerformanceWire.TempoFrom(op.SetTempo) },
            Wire.Op.KindOneofCase.PutCue or Wire.Op.KindOneofCase.RemoveCue => Cues.CueOps.Apply(scene, op),
            Wire.Op.KindOneofCase.PutZone when TableauWire.ZoneFrom(op.PutZone) is { } zone =>
                (scene.ZoneWith(zone.Id) is null ? scene.Without(zone.Id) : scene).WithZone(zone),
            Wire.Op.KindOneofCase.RemoveZone when op.RemoveZone.Length == 16 =>
                scene with { Zones = scene.Zones.RemoveAll(zone => zone.Id == new Guid(op.RemoveZone.Span, bigEndian: true)) },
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
