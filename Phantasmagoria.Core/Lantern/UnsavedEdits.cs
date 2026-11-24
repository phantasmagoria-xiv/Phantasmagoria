using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lantern;

// The live edits sent that Lantern hasn't yet said it stored, each with the room as it was before it. Should the line
// drop, the host's own changes are counted from the room before the first of them, so none sent and lost is left out.
public sealed class UnsavedEdits
{
    // A server that never says what it stored would have every edit kept: past this many, only the earliest are.
    private const int MostKept = 1024;

    private readonly Queue<(ulong Sequence, Scene Before)> sent = new();
    private ulong lastSent;

    public Scene? Before => sent.TryPeek(out var first) ? first.Before : null;

    public bool AllStored => sent.Count == 0;

    // The number the edit is sent under.
    public ulong Sent(Scene before)
    {
        lastSent++;
        if (sent.Count < MostKept)
        {
            sent.Enqueue((lastSent, before));
        }

        return lastSent;
    }

    // Lantern stored every edit up to this one. The last kept stays while any sent after it, kept or not, may still be lost.
    public void Stored(ulong upTo)
    {
        while (sent.TryPeek(out var first) && first.Sequence <= upTo && (sent.Count > 1 || upTo >= lastSent))
        {
            sent.Dequeue();
        }
    }

    public void Clear() => sent.Clear();
}
