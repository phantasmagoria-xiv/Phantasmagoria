using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What is shared to the workshop must stand anywhere: pictures and models a group uploaded stay with the group.
public sealed record Shareable(Scene Scene, int LeftOut)
{
    public bool IsEmpty => Scene.ItemCount() == 0 && Scene.Environment.IsEmpty && Scene.Zones.IsEmpty;
}

public static class WorkshopLayouts
{
    public const string Prefab = "prefab";
    public const string Scene = "scene";

    // Posters and the group's own models are left out. A furnishing wearing a picture and a light throwing one go plain.
    public static Shareable ShareableOf(Scenes.Scene scene)
    {
        var kept = scene with
        {
            Furnishings = scene.Furnishings
                .RemoveAll(item => item.Model.IsPoster || item.Model.IsMade)
                .ConvertAll(item => item.Model.IsCovered ? item with { Model = item.Model.Covered(null, 0) } : item),
            Lights = scene.Lights.ConvertAll(light => light.Picture is null ? light : light with { Picture = null }),
        };
        var leftOut = scene.Furnishings.Count(item => item.Model.IsPoster || item.Model.IsMade || item.Model.IsCovered)
            + scene.Lights.Count(light => light.Picture is not null);
        return new Shareable(kept, leftOut);
    }

    public static Shareable ShareableOf(Prefab prefab) => ShareableOf(prefab.Items);

    public static Prefab? PrefabFrom(string name, byte[] document) =>
        TableauWire.FromBytes(document) is { } items && GroupName.Clean(name) is { } label && items.ItemCount() > 0
            ? new Prefab(label, items.Furnishings, items.Lights, items.Effects)
            : null;

    public static string Counts(int furnishings, int lights, int effects, int zones = 0, int cues = 0)
    {
        var parts = new[] { (furnishings, "furnishing"), (lights, "light"), (effects, "effect"), (zones, "zone"), (cues, "cue") }
            .Where(part => part.Item1 > 0)
            .Select(part => Counted.Of(part.Item1, part.Item2))
            .ToArray();
        return parts.Length == 0 ? "nothing" : string.Join(", ", parts);
    }
}
