using Phantasmagoria.Core.Cues;

namespace Phantasmagoria.Core.Scenes;

// Groups read as folders. An item's group stays the exact label lights and cues go by. A folder is every group at or under a path.
public static class SceneFolders
{
    // Every folder holding something, and every folder above one.
    public static IReadOnlySet<string> Folders(this Scene scene) =>
        scene.Groups().SelectMany(GroupPath.Lineage).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlySet<Guid> Within(this Scene scene, string folder) =>
        scene.Furnishings.Where(item => GroupPath.IsWithin(item.Group, folder)).Select(item => item.Id)
            .Concat(scene.Lights.Where(item => GroupPath.IsWithin(item.Group, folder)).Select(item => item.Id))
            .Concat(scene.Effects.Where(item => GroupPath.IsWithin(item.Group, folder)).Select(item => item.Id))
            .Concat(scene.Zones.Where(item => GroupPath.IsWithin(item.Group, folder)).Select(item => item.Id))
            .ToHashSet();

    // The folder and all beneath it take a new path, and the cues that show or hide those groups follow them there.
    // Nothing changes when a group would end up deeper or longer than a path may be.
    public static Scene WithFolderMoved(this Scene scene, string from, string to)
    {
        var moved = scene.Groups().Where(group => GroupPath.IsWithin(group, from)).ToDictionary(group => group, group => GroupPath.Moved(group, from, to));
        if (from == to || GroupPath.IsWithin(to, from) || moved.Any(pair => GroupPath.Clean(pair.Value) != pair.Value))
        {
            return scene;
        }

        var cues = scene.Cues.WithGroupsMoved(group => GroupPath.Moved(group, from, to));
        if (moved.Count == 0 && ReferenceEquals(cues, scene.Cues))
        {
            return scene;
        }

        string? Now(string? group) => group is null ? null : moved.GetValueOrDefault(group, group);
        return scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => item with { Group = Now(item.Group) }),
            Lights = scene.Lights.ConvertAll(item => item with { Group = Now(item.Group) }),
            Effects = scene.Effects.ConvertAll(item => item with { Group = Now(item.Group) }),
            Zones = scene.Zones.ConvertAll(item => item with { Group = Now(item.Group) }),
            Cues = cues,
        };
    }
}
