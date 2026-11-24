using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

public enum OutlineKind
{
    Group,
    Furnishing,
    Light,
    Effect,
    Zone,
}

// The label is the name worked out from what the item is. The name is the host's own, where they gave one.
public sealed record OutlineItem(
    OutlineKind Kind,
    Guid Id,
    string Label,
    string? Group,
    FurnishingModel? Model = null,
    string? Name = null,
    int Tag = 0,
    string? Note = null)
{
    public string Title => Name ?? Label;
}

// A line of the outliner is known by its item, or by its folder's path.
public readonly record struct OutlineKey(Guid Id, string? Folder = null)
{
    public bool IsFolder => Folder is not null;
}

// One line of the outliner. A folder's line stands for everything shown inside it, and its group is its whole path;
// an item's line stands for itself. An item with a name of its own keeps the worked-out one as its kind.
public sealed record OutlineRow(
    OutlineKind Kind,
    Guid Id,
    string Label,
    string? Group,
    int Depth,
    IReadOnlyList<Guid> Members,
    FurnishingModel? Model = null,
    int Tag = 0,
    string? Note = null,
    string? WorkedOutLabel = null,
    bool IsFolded = false)
{
    public bool IsGroup => Kind == OutlineKind.Group;

    public OutlineKey Key => IsGroup ? new OutlineKey(Guid.Empty, Group) : new OutlineKey(Id);
}

// What the outliner is narrowed to. The words are looked for in an item's name, what it is, its folders and its note.
// Signs are furnishings, but are often looked for on their own.
public sealed record OutlineFilter(string? Words = null, OutlineKind? Kind = null, int? Tag = null, bool OnlyText = false)
{
    public static readonly OutlineFilter Nothing = new();

    public bool IsOn => !string.IsNullOrWhiteSpace(Words) || Kind is not null || Tag is not null || OnlyText;

    public bool Admits(OutlineItem item)
    {
        var wanted = Words?.Trim() ?? string.Empty;
        bool Holds(string? text) => text?.Contains(wanted, StringComparison.OrdinalIgnoreCase) ?? false;

        return (Kind is null || item.Kind == Kind)
            && (!OnlyText || item.Model is { IsText: true })
            && (Tag is null || item.Tag == Tag)
            && (wanted.Length == 0 || Holds(item.Name) || Holds(item.Label) || Holds(item.Group) || Holds(item.Note));
    }
}

public static class Outline
{
    // Names and notes are what hosts wrote for one another. The outline of a guest's studio is made without them.
    public static IReadOnlyList<OutlineItem> ItemsOf(
        Scene scene,
        Func<FurnishingModel, string> nameOfFurnishing,
        bool withWhatHostsWrote = true,
        Func<string, string>? nameOfEffect = null)
    {
        nameOfEffect ??= path => Path.GetFileNameWithoutExtension(path);
        string? Written(string? text) => withWhatHostsWrote ? text : null;
        return
        [
            .. scene.Furnishings.Select(item =>
                new OutlineItem(OutlineKind.Furnishing, item.Id, nameOfFurnishing(item.Model), item.Group, item.Model, Written(item.Name), item.Tag, Written(item.Note))),
            .. scene.Lights.Select((item, index) =>
                new OutlineItem(OutlineKind.Light, item.Id, $"Light {index + 1} ({item.Shape}, {item.Animation.Kind})", item.Group, null, Written(item.Name), item.Tag, Written(item.Note))),
            .. scene.Effects.Select(item =>
                new OutlineItem(OutlineKind.Effect, item.Id, nameOfEffect(item.Path), item.Group, null, Written(item.Name), item.Tag, Written(item.Note))),
            .. scene.Zones.Select((item, index) =>
                new OutlineItem(OutlineKind.Zone, item.Id, $"Zone {index + 1} ({item.Shape})", item.Group, null, Written(item.Name), item.Tag, Written(item.Note))),
        ];
    }

    public static IReadOnlyList<OutlineRow> Rows(IReadOnlyList<OutlineItem> items, string? filter, IReadOnlySet<string> folded) =>
        Rows(items, new OutlineFilter(filter), folded);

    // A tree: in each folder its folders come first and then its items, both by name. A filter shows every match,
    // whatever is folded away, and leaves out the folders nothing matches in. Folders that hold nothing yet are shown when asked for.
    public static IReadOnlyList<OutlineRow> Rows(
        IReadOnlyList<OutlineItem> items,
        OutlineFilter filter,
        IReadOnlySet<string> folded,
        IEnumerable<string>? emptyFolders = null)
    {
        var top = new Folder(null);
        var folders = new Dictionary<string, Folder>(StringComparer.Ordinal);
        Folder At(string path)
        {
            if (!folders.TryGetValue(path, out var folder))
            {
                folders[path] = folder = new Folder(path);
                (GroupPath.ParentOf(path) is { } parent ? At(parent) : top).Folders.Add(folder);
            }

            return folder;
        }

        foreach (var item in items.Where(filter.Admits))
        {
            (item.Group is { } group ? At(group) : top).Items.Add(item);
        }

        if (!filter.IsOn)
        {
            foreach (var empty in emptyFolders ?? [])
            {
                At(empty);
            }
        }

        var rows = new List<OutlineRow>();
        Write(top, depth: 0);
        return rows;

        void Write(Folder folder, int depth)
        {
            foreach (var inner in folder.Folders.OrderBy(inner => GroupPath.LeafOf(inner.Path!), NaturalOrder.Instance))
            {
                var isFolded = !filter.IsOn && folded.Contains(inner.Path!);
                rows.Add(new OutlineRow(OutlineKind.Group, Guid.Empty, GroupPath.LeafOf(inner.Path!), inner.Path, depth, [.. inner.Everything()], IsFolded: isFolded));
                if (!isFolded)
                {
                    Write(inner, depth + 1);
                }
            }

            rows.AddRange(folder.Items.OrderBy(item => item.Title, NaturalOrder.Instance).Select(item => new OutlineRow(
                item.Kind,
                item.Id,
                item.Title,
                item.Group,
                depth,
                [item.Id],
                item.Model,
                item.Tag,
                item.Note,
                item.Name is null ? null : item.Label)));
        }
    }

    // Every item on the lines from one item to another, in the order shown. A fold between them hides nothing from the range.
    public static IReadOnlyList<Guid> Range(IReadOnlyList<OutlineRow> rows, Guid from, Guid to)
    {
        var shown = rows.Where(row => !row.IsGroup).Select(row => row.Id).ToList();
        var (start, end) = (shown.IndexOf(from), shown.IndexOf(to));
        if (end < 0)
        {
            return [];
        }

        if (start < 0)
        {
            return [to];
        }

        var ordered = shown.GetRange(Math.Min(start, end), Math.Abs(end - start) + 1);
        if (start > end)
        {
            ordered.Reverse();
        }

        return ordered;
    }

    public static int IndexOf(IReadOnlyList<OutlineRow> rows, OutlineKey key)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].Key == key)
            {
                return index;
            }
        }

        return -1;
    }

    // The line a number of lines away, stopping at either end. From nowhere, the first line going down and the last going up.
    public static int Stepped(IReadOnlyList<OutlineRow> rows, OutlineKey? from, int by)
    {
        if (rows.Count == 0)
        {
            return -1;
        }

        var index = from is { } key ? IndexOf(rows, key) : -1;
        return index < 0 ? (by < 0 ? rows.Count - 1 : 0) : Math.Clamp(index + by, 0, rows.Count - 1);
    }

    // The line of the folder a line sits in, or nothing for a line at the top.
    public static int ParentOf(IReadOnlyList<OutlineRow> rows, int index)
    {
        if (index < 0 || index >= rows.Count)
        {
            return -1;
        }

        var row = rows[index];
        var parent = row.IsGroup ? GroupPath.ParentOf(row.Group!) : row.Group;
        return parent is null ? -1 : IndexOf(rows, new OutlineKey(Guid.Empty, parent));
    }

    private sealed class Folder(string? path)
    {
        public string? Path => path;

        public List<Folder> Folders { get; } = [];

        public List<OutlineItem> Items { get; } = [];

        public IEnumerable<Guid> Everything() => Items.Select(item => item.Id).Concat(Folders.SelectMany(inner => inner.Everything()));
    }
}
