using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Scenes;

// What the venue takes from the workshop. A scene names a picture or model by the version that was placed; it is shown
// as that item's newest. Adult content is shown only when the player both allows it and is confirmed as an adult;
// otherwise posters and models made of it are left out, and lights and housing items that would wear it go plain.
public sealed class WorkshopShelf
{
    public static readonly WorkshopShelf Empty = new([]);

    private readonly ImmutableDictionary<string, string> newest;
    private readonly ImmutableHashSet<string> adult;
    private readonly ConditionalWeakTable<Scene, Scene> withAdult = [];
    private readonly ConditionalWeakTable<Scene, Scene> withoutAdult = [];

    public WorkshopShelf(IReadOnlyList<WorkshopItem> items)
    {
        Items = items;
        newest = items.SelectMany(item => item.Versions.Where(version => version != item.Current).Select(version => KeyValuePair.Create(version, item.Current)))
            .DistinctBy(pair => pair.Key)
            .ToImmutableDictionary();
        adult = [.. items.Where(item => item.Adult).SelectMany(item => item.Versions.Append(item.Current).Concat(item.Picture is { } picture ? [picture] : []))];
    }

    public IReadOnlyList<WorkshopItem> Items { get; }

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
