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
        var staying = from.Cues.Where(cue => kept.Contains(cue.Id)).Select(cue => cue.Id).ToList();

        // A cue that is put lands where it already is, or at the end. So from the first cue that is out of its place,
        // every cue is taken out and put again, which leaves them in the order they are now in.
        var inPlace = 0;
        while (inPlace < staying.Count && staying[inPlace].Equals(to.Cues[inPlace].Id))
        {
            inPlace++;
        }

        return from.Cues.Where(cue => !kept.Contains(cue.Id)).Select(cue => cue.Id)
            .Concat(staying.Skip(inPlace))
            .Select(id => new Wire.Op { RemoveCue = id })
            .Concat(to.Cues
                .Where((cue, index) => index >= inPlace || !held[cue.Id].Equals(cue))
                .Select(cue => new Wire.Op { PutCue = cue }));
    }

    public static Scene Apply(Scene scene, Wire.Op op) => op.KindCase switch
    {
        Wire.Op.KindOneofCase.PutCue when CueWire.FromWire(op.PutCue) is { } cue => scene.WithCueAsReceived(cue),
        Wire.Op.KindOneofCase.RemoveCue when op.RemoveCue.Length == 16 => scene.WithoutCue(new Guid(op.RemoveCue.Span, bigEndian: true)),
        _ => scene,
    };
}
