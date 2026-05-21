namespace Phantasmagoria.Core.Scenes;

// What a host has written on an item: its name, its colour tag and its note.
public readonly record struct ItemLabel(string? Name, int Tag, string? Note)
{
    public ItemLabel Tidied() => new(ItemName.Clean(Name), ColourTag.Clean(Tag), ItemNote.Clean(Note));
}

public static class SceneLabels
{
    public static ItemLabel? LabelOf(this Scene scene, Guid id)
    {
        if (scene.Furnishings.Find(item => item.Id == id) is { } furnishing)
        {
            return new ItemLabel(furnishing.Name, furnishing.Tag, furnishing.Note);
        }

        if (scene.Lights.Find(item => item.Id == id) is { } light)
        {
            return new ItemLabel(light.Name, light.Tag, light.Note);
        }

        if (scene.Zones.Find(item => item.Id == id) is { } zone)
        {
            return new ItemLabel(zone.Name, zone.Tag, zone.Note);
        }

        return scene.Effects.Find(item => item.Id == id) is { } effect ? new ItemLabel(effect.Name, effect.Tag, effect.Note) : null;
    }

    // The tag all of these items carry, when they carry the same one.
    public static int? TagSharedBy(this Scene scene, IReadOnlySet<Guid> ids)
    {
        var chosen = scene.Only(ids);
        var tags = chosen.Furnishings.Select(item => item.Tag)
            .Concat(chosen.Lights.Select(item => item.Tag))
            .Concat(chosen.Effects.Select(item => item.Tag))
            .Concat(chosen.Zones.Select(item => item.Tag))
            .Distinct()
            .Take(2)
            .ToArray();
        return tags is [var only] ? only : null;
    }

    public static Scene Named(this Scene scene, Guid id, string? name) =>
        scene.Relabelled(other => other == id, (_, label) => label with { Name = name });

    public static Scene Noted(this Scene scene, Guid id, string? note) =>
        scene.Relabelled(other => other == id, (_, label) => label with { Note = note });

    public static Scene Tagged(this Scene scene, IReadOnlySet<Guid> ids, int tag) =>
        scene.Relabelled(ids.Contains, (_, label) => label with { Tag = tag });

    // Names the items in the order given: each "#" in the pattern stands for the item's number, and a pattern
    // without one has the number put after it. An empty pattern takes the names away.
    public static Scene NamedInTurn(this Scene scene, IReadOnlyList<Guid> ids, string? pattern)
    {
        var places = Enumerable.Range(0, ids.Count).ToDictionary(place => ids[place], place => place + 1);
        return scene.Relabelled(places.ContainsKey, (id, label) => label with { Name = Numbered(pattern, places[id]) });
    }

    public static string? Numbered(string? pattern, int number)
    {
        if (ItemName.Clean(pattern) is not { } wanted)
        {
            return null;
        }

        var start = wanted.IndexOf('#');
        if (start < 0)
        {
            return ItemName.Clean($"{Shortened(wanted, ItemName.Longest - $" {number}".Length)} {number}");
        }

        var end = start;
        while (end < wanted.Length && wanted[end] == '#')
        {
            end++;
        }

        return ItemName.Clean($"{wanted[..start]}{number.ToString().PadLeft(end - start, '0')}{wanted[end..]}");
    }

    private static string Shortened(string name, int length) => name.Length <= length ? name : name[..Math.Max(length, 0)].TrimEnd();

    // A scene nothing was changed in is given back as it was, so an edit that changes nothing is no undo step.
    private static Scene Relabelled(this Scene scene, Func<Guid, bool> isChosen, Func<Guid, ItemLabel, ItemLabel> change)
    {
        var changed = false;
        ItemLabel? Wanted(Guid id, string? name, int tag, string? note)
        {
            if (!isChosen(id))
            {
                return null;
            }

            var held = new ItemLabel(name, tag, note);
            var wanted = change(id, held).Tidied();
            changed |= wanted != held;
            return wanted == held ? null : wanted;
        }

        var furnishings = scene.Furnishings.ConvertAll(item =>
            Wanted(item.Id, item.Name, item.Tag, item.Note) is { } label ? item with { Name = label.Name, Tag = label.Tag, Note = label.Note } : item);
        var lights = scene.Lights.ConvertAll(item =>
            Wanted(item.Id, item.Name, item.Tag, item.Note) is { } label ? item with { Name = label.Name, Tag = label.Tag, Note = label.Note } : item);
        var effects = scene.Effects.ConvertAll(item =>
            Wanted(item.Id, item.Name, item.Tag, item.Note) is { } label ? item with { Name = label.Name, Tag = label.Tag, Note = label.Note } : item);
        var zones = scene.Zones.ConvertAll(item =>
            Wanted(item.Id, item.Name, item.Tag, item.Note) is { } label ? item with { Name = label.Name, Tag = label.Tag, Note = label.Note } : item);
        return changed ? scene with { Furnishings = furnishings, Lights = lights, Effects = effects, Zones = zones } : scene;
    }
}
