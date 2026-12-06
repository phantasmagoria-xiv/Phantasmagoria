using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Scenes;

// A saved arrangement. Positions are measured from its footing, so it can be stamped anywhere.
public sealed record Prefab(
    string Name,
    ImmutableList<SceneFurnishing> Furnishings,
    ImmutableList<SceneLight> Lights,
    ImmutableList<SceneEffect> Effects)
{
    [JsonIgnore]
    public Scene Items => Scene.Empty with { Furnishings = Furnishings, Lights = Lights, Effects = Effects };

    [JsonIgnore]
    public int ItemCount => Furnishings.Count + Lights.Count + Effects.Count;

    public static Prefab? Of(string name, Scene scene, IReadOnlySet<Guid> ids)
    {
        var items = scene.Only(ids) with { Zones = [] };
        if (GroupName.Clean(name) is not { } label || items.FootingOf(ids) is not { } footing)
        {
            return null;
        }

        var arrangement = items.Moved(ids, -footing).Grouped(ids, null).InZone(ids, null);
        return new Prefab(label, arrangement.Furnishings, arrangement.Lights, arrangement.Effects);
    }

    // The stamp is one group named after the prefab, made of items the scene has never held.
    public Scene StampedAt(Vector3 spot, Func<Guid> newId)
    {
        var all = Items.Ids();
        return Items.Moved(all, spot).Grouped(all, Name).WithFreshIds(newId);
    }
}

public sealed class PrefabLibrary
{
    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true, WriteIndented = true };

    private readonly List<Prefab> prefabs = [];

    public IReadOnlyList<Prefab> Prefabs => prefabs;

    public void Save(Prefab prefab)
    {
        Remove(prefab.Name);
        prefabs.Add(prefab);
        prefabs.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
    }

    public void Remove(string name) =>
        prefabs.RemoveAll(prefab => string.Equals(prefab.Name, name, StringComparison.OrdinalIgnoreCase));

    public string ToJson() => JsonSerializer.Serialize(prefabs, Format);

    public static PrefabLibrary FromJson(string json)
    {
        var library = new PrefabLibrary();
        try
        {
            foreach (var prefab in (JsonSerializer.Deserialize<List<Prefab?>>(json, Format) ?? []).Select(Sound).OfType<Prefab>())
            {
                library.Save(prefab);
            }
        }
        catch (JsonException)
        {
        }

        return library;
    }

    // A file edited by hand is held to what a tableau may hold. A prefab that cannot be is left out.
    private static Prefab? Sound(Prefab? read)
    {
        if (read is null || GroupName.Clean(read.Name) is not { } name)
        {
            return null;
        }

        var items = Scene.Empty with
        {
            Furnishings = read.Furnishings ?? [],
            Lights = read.Lights ?? [],
            Effects = (read.Effects ?? []).RemoveAll(effect => effect.Path is null),
        };
        return SceneBudget.Admits(items) && TableauWire.FromBytes(TableauWire.ToBytes(items)) is { IsEmpty: false } sound
            ? new Prefab(name, sound.Furnishings, sound.Lights, sound.Effects)
            : null;
    }
}
