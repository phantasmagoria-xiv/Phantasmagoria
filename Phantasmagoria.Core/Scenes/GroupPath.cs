namespace Phantasmagoria.Core.Scenes;

// A group's label read as folders: "Dance floor/Rig" is the folder Rig inside the folder Dance floor.
public static class GroupPath
{
    public const char Separator = '/';
    public const int Deepest = 4;
    public const int Longest = 120;

    // The path as Lantern accepts it. Empty folder names are dropped and folders past the fourth are left off;
    // a folder name no group could have, or a path too long, gives nothing.
    public static string? Clean(string? path)
    {
        if (path is null || !path.Contains(Separator))
        {
            return GroupName.Clean(path);
        }

        var folders = new List<string>(Deepest);
        foreach (var part in path.Split(Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (GroupName.Clean(part) is not { } folder)
            {
                return null;
            }

            if (folders.Count < Deepest)
            {
                folders.Add(folder);
            }
        }

        var cleaned = string.Join(Separator, folders);
        return cleaned.Length is > 0 and <= Longest ? cleaned : null;
    }

    // One folder's own name, which cannot hold the separator.
    public static string? CleanFolder(string? name) => name is not null && name.Contains(Separator) ? null : GroupName.Clean(name);

    public static int DepthOf(string path) => path.AsSpan().Count(Separator) + 1;

    public static string LeafOf(string path) => path[(path.LastIndexOf(Separator) + 1)..];

    public static string? ParentOf(string path) => path.LastIndexOf(Separator) is >= 0 and var cut ? path[..cut] : null;

    public static string Within(string? parent, string leaf) => parent is null ? leaf : $"{parent}{Separator}{leaf}";

    public static bool IsWithin(string? path, string folder) =>
        path is not null
        && path.StartsWith(folder, StringComparison.Ordinal)
        && (path.Length == folder.Length || path[folder.Length] == Separator);

    // The folder itself and every folder above it, outermost first.
    public static IEnumerable<string> Lineage(string path)
    {
        for (var cut = path.IndexOf(Separator); cut >= 0; cut = path.IndexOf(Separator, cut + 1))
        {
            yield return path[..cut];
        }

        yield return path;
    }

    // Where a path at or under one folder stands once that folder is another.
    public static string Moved(string path, string from, string to) => IsWithin(path, from) ? to + path[from.Length..] : path;

    public static string NotAmong(IReadOnlySet<string> taken, string wanted)
    {
        if (!taken.Contains(wanted))
        {
            return wanted;
        }

        var parent = ParentOf(wanted);
        var room = Math.Min(GroupName.Longest, Longest - (parent is null ? 0 : parent.Length + 1));
        var siblings = taken.Where(path => ParentOf(path) == parent).Select(LeafOf).ToHashSet(StringComparer.Ordinal);
        return Within(parent, GroupName.NotAmong(siblings, LeafOf(wanted), room));
    }
}
