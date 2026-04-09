using Phantasmagoria.Core.Scenes;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Cues;

// Cues travel like everything else while a stage is edited live: one put or removed at a time.
public static class CueOps
{
    public static IEnumerable<Wire.Op> Between(Wire.Tableau from, Wire.Tableau to)
    {
        var held = from.Cues.ToDictionary(cue => cue.Id);
        var kept = to.Cues.Select(cue => cue.Id).ToHashSet();
        return from.Cues.Where(cue => !kept.Contains(cue.Id)).Select(cue => new Wire.Op { RemoveCue = cue.Id })
            .Concat(to.Cues
                .Where(cue => !held.TryGetValue(cue.Id, out var earlier) || !earlier.Equals(cue))
                .Select(cue => new Wire.Op { PutCue = cue }));
    }

    public static Scene Apply(Scene scene, Wire.Op op) => op.KindCase switch
    {
        Wire.Op.KindOneofCase.PutCue when CueWire.FromWire(op.PutCue) is { } cue => scene.WithCue(cue),
        Wire.Op.KindOneofCase.RemoveCue when op.RemoveCue.Length == 16 => scene.WithoutCue(new Guid(op.RemoveCue.Span, bigEndian: true)),
        _ => scene,
    };
}
