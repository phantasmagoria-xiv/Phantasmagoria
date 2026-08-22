using Phantasmagoria.Core.Scenes;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Staging;

// Each frame every part of a hologram is drawn as see-through as it is at that moment; an item that stops being one is
// made solid again, once. The game keeps what it is given until it is told otherwise, and a part made afresh starts solid.
internal sealed unsafe class Holograms
{
    private readonly HashSet<Guid> shown = [];

    public void Tend(Guid id, Hologram? hologram, double seconds, IReadOnlyList<nint> parts)
    {
        if (hologram is { } look)
        {
            shown.Add(id);
            Draw(parts, look.SeeThroughAt(seconds));
        }
        else if (shown.Remove(id))
        {
            Draw(parts, 0f);
        }
    }

    private static void Draw(IReadOnlyList<nint> parts, float seeThrough)
    {
        foreach (var part in parts)
        {
            if (part != 0)
            {
                ((BgObject*)part)->SetTransparency(seeThrough);
            }
        }
    }
}
