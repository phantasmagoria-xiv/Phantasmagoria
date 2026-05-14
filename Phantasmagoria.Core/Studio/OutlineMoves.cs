using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What is dragged in the outliner: one folder with all it holds, or loose items.
public sealed record OutlineDrag(IReadOnlyCollection<Guid> Items, string? Folder = null);

// Moving and renaming in the outliner. The folders given are all the stage has, the empty ones included;
// a target of no folder is the top of the stage.
public static class OutlineMoves
{
    public const string NewFolderName = "New folder";
    public const string TooDeep = "Folders can be at most four levels deep.";
    public const string TooLong = "The folder names together would be too long.";
    public const string AlreadyThere = "It is already there.";

    public static string? WhyNotInto(Scene scene, IReadOnlySet<string> folders, OutlineDrag drag, string? target)
    {
        if (drag.Folder is not { } folder)
        {
            return drag.Items.Count == 0 ? "There is nothing to move." : AnyIsElsewhere(scene, drag.Items, target) ? null : AlreadyThere;
        }

        if (GroupPath.IsWithin(target, folder))
        {
            return "A folder cannot go inside itself.";
        }

        return GroupPath.ParentOf(folder) == target ? AlreadyThere : WhyNotAt(folders, folder, LandingOf(folders, folder, target));
    }

    // Where a folder stands once dropped: under the target by its own name, or by a numbered one where that name is taken there.
    public static string LandingOf(IReadOnlySet<string> folders, string folder, string? target) =>
        GroupPath.NotAmong(folders, GroupPath.Within(target, GroupPath.LeafOf(folder)));

    // The scene is given back unchanged when the move is not allowed.
    public static Scene MovedInto(this Scene scene, IReadOnlySet<string> folders, OutlineDrag drag, string? target)
    {
        if (WhyNotInto(scene, folders, drag, target) is not null)
        {
            return scene;
        }

        return drag.Folder is { } folder
            ? scene.WithFolderMoved(folder, LandingOf(folders, folder, target))
            : scene.Grouped(drag.Items.ToHashSet(), target);
    }

    public static string? RenamedPath(string folder, string? wanted) =>
        GroupPath.CleanFolder(wanted) is { } name ? GroupPath.Within(GroupPath.ParentOf(folder), name) : null;

    public static string? WhyNotRenamed(IReadOnlySet<string> folders, string folder, string? wanted)
    {
        if (RenamedPath(folder, wanted) is not { } path)
        {
            return $"A folder's name is 1 to {GroupName.Longest} characters, without a slash.";
        }

        return path == folder ? null
            : folders.Contains(path) ? "A folder with that name is already here."
            : WhyNotAt(folders, folder, path);
    }

    // A folder nobody has named yet, inside another or at the top. Nothing where folders can go no deeper.
    public static string? NewFolderIn(IReadOnlySet<string> folders, string? parent)
    {
        if (parent is not null && GroupPath.DepthOf(parent) >= GroupPath.Deepest)
        {
            return null;
        }

        var path = GroupPath.NotAmong(folders, GroupPath.Within(parent, NewFolderName));
        return path.Length <= GroupPath.Longest ? path : null;
    }

    private static bool AnyIsElsewhere(Scene scene, IReadOnlyCollection<Guid> items, string? folder)
    {
        var ids = items as IReadOnlySet<Guid> ?? items.ToHashSet();
        return scene.Furnishings.Any(item => item.Group != folder && ids.Contains(item.Id))
            || scene.Lights.Any(item => item.Group != folder && ids.Contains(item.Id))
            || scene.Effects.Any(item => item.Group != folder && ids.Contains(item.Id));
    }

    private static string? WhyNotAt(IReadOnlySet<string> folders, string folder, string landing)
    {
        var inside = folders.Where(path => GroupPath.IsWithin(path, folder)).Append(folder).ToArray();
        var deeper = inside.Max(GroupPath.DepthOf) - GroupPath.DepthOf(folder);
        var longer = inside.Max(path => path.Length) - folder.Length;
        return GroupPath.DepthOf(landing) + deeper > GroupPath.Deepest ? TooDeep
            : landing.Length + longer > GroupPath.Longest ? TooLong
            : null;
    }
}
