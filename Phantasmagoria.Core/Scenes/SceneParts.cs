using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

// Taking some items out of a scene as an arrangement of their own, and bringing an arrangement into a scene.
public static class SceneParts
{
    public static IReadOnlySet<Guid> Ids(this Scene scene) =>
        scene.Furnishings.Select(item => item.Id)
            .Concat(scene.Lights.Select(item => item.Id))
            .Concat(scene.Effects.Select(item => item.Id))
            .Concat(scene.Zones.Select(item => item.Id))
            .ToHashSet();

    public static int ItemCount(this Scene scene) => scene.Furnishings.Count + scene.Lights.Count + scene.Effects.Count + scene.Zones.Count;

    public static Scene Only(this Scene scene, IReadOnlySet<Guid> ids) => Scene.Empty with
    {
        Furnishings = scene.Furnishings.RemoveAll(item => !ids.Contains(item.Id)),
        Lights = scene.Lights.RemoveAll(item => !ids.Contains(item.Id)),
        Effects = scene.Effects.RemoveAll(item => !ids.Contains(item.Id)),
        Zones = scene.Zones.RemoveAll(item => !ids.Contains(item.Id)),
    };

    public static Scene Without(this Scene scene, IReadOnlySet<Guid> ids) => ids.Count == 0
        ? scene
        : scene with
        {
            Furnishings = scene.Furnishings.RemoveAll(item => ids.Contains(item.Id)),
            Lights = scene.Lights.RemoveAll(item => ids.Contains(item.Id)),
            Effects = scene.Effects.RemoveAll(item => ids.Contains(item.Id)),
            Zones = scene.Zones.RemoveAll(item => ids.Contains(item.Id)),
        };

    public static Scene WithoutFurnishings(this Scene scene, Func<FurnishingModel, bool> keptOut) =>
        scene with { Furnishings = scene.Furnishings.RemoveAll(item => keptOut(item.Model)) };

    public static Scene WithFreshIds(this Scene scene, Func<Guid> newId)
    {
        var renumbered = scene.Ids().ToDictionary(id => id, _ => newId());
        Guid? Zoned(Guid? zone) => zone is { } id && renumbered.TryGetValue(id, out var now) ? now : zone;
        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => item with { Id = renumbered[item.Id], Zone = Zoned(item.Zone) }),
            Lights = scene.Lights.ConvertAll(item => item with { Id = renumbered[item.Id], Zone = Zoned(item.Zone) }),
            Effects = scene.Effects.ConvertAll(item => item with { Id = renumbered[item.Id], Zone = Zoned(item.Zone) }),
            Zones = scene.Zones.ConvertAll(item => item with { Id = renumbered[item.Id] }),
            Cues = scene.Cues.Following(renumbered, newId),
        };
    }

    // The arrivals' items are added. Their groups are renamed where a group here already has the name, so groups never merge by accident.
    // Folders arrive whole: the outermost one the arrivals fill is renamed, and what is inside it keeps its names.
    // An arrival in a zone that came with neither them nor the scene goes to the main stage.
    public static Scene Joined(this Scene scene, Scene arrivals)
    {
        var taken = scene.Folders().ToHashSet(StringComparer.Ordinal);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in arrivals.Groups().OrderBy(GroupPath.DepthOf))
        {
            if (GroupPath.ParentOf(group) is { } parent && GroupPath.Lineage(parent).LastOrDefault(renamed.ContainsKey) is { } outer)
            {
                renamed[group] = GroupPath.Moved(group, outer, renamed[outer]);
                continue;
            }

            var name = GroupPath.NotAmong(taken, group);
            taken.Add(name);
            renamed[group] = name;
        }

        string? Named(string? group) => group is null ? null : renamed.GetValueOrDefault(group);

        return (scene with
        {
            Furnishings = scene.Furnishings.AddRange(arrivals.Furnishings.Select(item => item with { Group = Named(item.Group) })),
            Lights = scene.Lights.AddRange(arrivals.Lights.Select(item => item with { Group = Named(item.Group) })),
            Effects = scene.Effects.AddRange(arrivals.Effects.Select(item => item with { Group = Named(item.Group) })),
            Zones = scene.Zones.AddRange(arrivals.Zones.Select(item => item with { Group = Named(item.Group) })),
            Cues = scene.Cues.AddRange(arrivals.Cues.WithGroupsMoved(group => renamed.GetValueOrDefault(group, group)).Where(cue => scene.CueWith(cue.Id) is null)),
        }).Rehomed();
    }
}
