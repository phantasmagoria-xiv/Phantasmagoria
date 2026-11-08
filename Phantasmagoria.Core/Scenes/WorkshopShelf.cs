using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Scenes;

// What the player can reach in the workshop: the shelves they read and the items behind digests a scene places. A scene
// names a picture or model by the version that was placed. It is shown as that item's newest. Adult content is shown only when the player both allows it and is confirmed as an adult;
// otherwise posters and models made of it are left out, and lights and housing items that would wear it go plain.
public sealed class WorkshopShelf
{
    public static readonly WorkshopShelf Empty = new([]);

    private readonly ImmutableDictionary<string, string> newest;
    private readonly ImmutableHashSet<string> adult;
    private readonly ImmutableDictionary<string, WorkshopItem> named;
    private readonly ConditionalWeakTable<Scene, Scene> withAdult = [];
    private readonly ConditionalWeakTable<Scene, Scene> withoutAdult = [];

    public WorkshopShelf(IReadOnlyList<WorkshopItem> items)
    {
        Items = items;
        newest = items.SelectMany(item => item.Versions.Where(version => version != item.Current).Select(version => KeyValuePair.Create(version, item.Current)))
            .DistinctBy(pair => pair.Key)
            .ToImmutableDictionary();
        adult = [.. items.Where(item => item.Adult).SelectMany(DigestsOf)];
        named = items.SelectMany(item => DigestsOf(item).Select(digest => KeyValuePair.Create(digest, item))).DistinctBy(pair => pair.Key).ToImmutableDictionary();
    }

    // One shelf of several, each item once.
    public static WorkshopShelf Of(params IReadOnlyList<WorkshopItem>[] shelves) => new([.. shelves.SelectMany(shelf => shelf).DistinctBy(item => item.Id)]);

    public IReadOnlyList<WorkshopItem> Items { get; }

    public bool Knows(string? digest) => digest is not null && named.ContainsKey(digest);

    // The item a digest belongs to, by any of its versions or the picture that paints it.
    public WorkshopItem? ItemOf(string? digest) => digest is not null && named.TryGetValue(digest, out var item) ? item : null;

    // Every picture and model a scene places, which may be the workshop's or the group's own.
    public static IReadOnlyCollection<string> DigestsIn(Scene scene) =>
        [.. scene.Furnishings.SelectMany(item => new[] { item.Model.Picture, item.Model.Shape }).Concat(scene.Lights.Select(light => light.Picture)).OfType<string>().Distinct()];

    private static IEnumerable<string> DigestsOf(WorkshopItem item) => item.Versions.Append(item.Current).Concat(item.Picture is { } picture ? [picture] : []);

    public bool IsAdult(string? digest) => digest is not null && adult.Contains(digest);

    public string? Newest(string? digest) => digest is not null && newest.TryGetValue(digest, out var current) ? current : digest;

    public Scene Applied(Scene scene, bool showsAdult)
    {
        if (newest.IsEmpty && (showsAdult || adult.IsEmpty))
        {
            return scene;
        }

        return (showsAdult ? withAdult : withoutAdult).GetValue(scene, held => held with
        {
            Furnishings = Furnished(held.Furnishings, showsAdult),
            Lights = held.Lights.ConvertAll(light => light.Picture is null ? light : light with { Picture = Shown(light.Picture, showsAdult) }),
        });
    }

    private string? Shown(string? digest, bool showsAdult) => !showsAdult && IsAdult(digest) ? null : Newest(digest);

    private ImmutableList<SceneFurnishing> Furnished(ImmutableList<SceneFurnishing> furnishings, bool showsAdult) =>
        furnishings
            .RemoveAll(item => !showsAdult && (IsAdult(item.Model.Shape) || (item.Model.IsPoster && IsAdult(item.Model.Picture))))
            .ConvertAll(item =>
            {
                var model = item.Model;
                var picture = Shown(model.Picture, showsAdult);
                var shown = model.IsCovered && picture is null ? model.Plain : model with { Picture = picture, Shape = Newest(model.Shape) };
                return shown == model ? item : item with { Model = shown };
            });
}
