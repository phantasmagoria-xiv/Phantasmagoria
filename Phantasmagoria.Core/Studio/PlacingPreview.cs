using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// The furnishings a placing would add, as see-through stand-ins that walk through nothing. Each takes a fixed name by
// its place in the list, so the same preview a frame later is the same items moved.
public static class PlacingPreview
{
    public static readonly Hologram Look = new(0.55f, Flickers: true);

    private static readonly byte[] Mark = [0x9e, 0x51, 0x0b, 0x6e];

    public static IReadOnlyList<SceneFurnishing> Of(Scene before, Scene after)
    {
        var there = before.Furnishings.Select(item => item.Id).ToHashSet();
        return [.. after.Furnishings.Where(item => !there.Contains(item.Id)).Select((item, at) => item with { Id = IdOf(at), Collides = false, Hologram = Look })];
    }

    private static Guid IdOf(int at)
    {
        var bytes = new byte[16];
        Mark.CopyTo(bytes, 0);
        BitConverter.GetBytes(at).CopyTo(bytes, 12);
        return new Guid(bytes);
    }
}
