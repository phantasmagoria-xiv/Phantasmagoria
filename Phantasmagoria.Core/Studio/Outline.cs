using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

public enum OutlineKind
{
    Group,
    Furnishing,
    Light,
    Effect,
}

public sealed record OutlineItem(OutlineKind Kind, Guid Id, string Label, string? Group, FurnishingModel? Model = null);

// One line of the outliner. A group's line stands for its members; an item's line stands for itself.
public sealed record OutlineRow(OutlineKind Kind, Guid Id, string Label, string? Group, int Depth, IReadOnlyList<Guid> Members, FurnishingModel? Model = null)
{
    public bool IsGroup => Kind == OutlineKind.Group;
}

public static class Outline
{
    public static IReadOnlyList<OutlineItem> ItemsOf(Scene scene, Func<FurnishingModel, string> nameOfFurnishing) =>
    [
        .. scene.Furnishings.Select(item => new OutlineItem(OutlineKind.Furnishing, item.Id, nameOfFurnishing(item.Model), item.Group, item.Model)),
        .. scene.Lights.Select((item, index) => new OutlineItem(OutlineKind.Light, item.Id, $"Light {index + 1} ({item.Shape}, {item.Animation.Kind})", item.Group)),
        .. scene.Effects.Select(item => new OutlineItem(OutlineKind.Effect, item.Id, Path.GetFileNameWithoutExtension(item.Path), item.Group)),
    ];

    // Groups come first by name, then the items in no group. A filter shows every match, whatever is folded away.
    public static IReadOnlyList<OutlineRow> Rows(IReadOnlyList<OutlineItem> items, string? filter, IReadOnlySet<string> folded)
    {
        var wanted = filter?.Trim() ?? string.Empty;
        var filtering = wanted.Length > 0;
        bool Matches(OutlineItem item) =>
            !filtering
            || item.Label.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || (item.Group?.Contains(wanted, StringComparison.OrdinalIgnoreCase) ?? false);

        var rows = new List<OutlineRow>();
        var groups = items.Where(item => item.Group is not null && Matches(item))
            .GroupBy(item => item.Group!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var members = group.ToArray();
            rows.Add(new OutlineRow(OutlineKind.Group, Guid.Empty, group.Key, group.Key, 0, [.. members.Select(member => member.Id)]));
            if (filtering || !folded.Contains(group.Key))
            {
                rows.AddRange(members.Select(member => RowOf(member, depth: 1)));
            }
        }

        rows.AddRange(items.Where(item => item.Group is null && Matches(item)).Select(item => RowOf(item, depth: 0)));
        return rows;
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

    private static OutlineRow RowOf(OutlineItem item, int depth) =>
        new(item.Kind, item.Id, item.Label, item.Group, depth, [item.Id], item.Model);
}
