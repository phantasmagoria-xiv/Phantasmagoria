namespace Phantasmagoria.Core.Effects;

public enum EffectOrder
{
    NamedFirst,
    ByName,
    ByKind,
}

// How the effect browser narrows and orders what it lists.
public static class EffectShelf
{
    public const string Unkinded = "Other";

    private static readonly Comparer<EffectLabel> NamedFirst = Comparer<EffectLabel>.Create(EffectLabel.NamedFirst);

    // Kinds that differ only in detail, like "Cone 90°" and "Cone 120°", are one kind here.
    public static string KindOf(EffectLabel label) => label.Kind?.Split(' ', 2)[0] ?? Unkinded;

    // The kinds worth offering as filters: none when everything listed is of one kind.
    public static IReadOnlyList<string> KindsAmong(IEnumerable<EffectLabel> labels)
    {
        var kinds = labels.Select(KindOf).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return kinds.Length < 2 ? [] : [.. kinds.Where(kind => kind != Unkinded).Order(StringComparer.OrdinalIgnoreCase), .. kinds.Where(kind => kind == Unkinded)];
    }

    public static bool IsOfKind(EffectLabel label, string? kind) => kind is null || string.Equals(KindOf(label), kind, StringComparison.OrdinalIgnoreCase);

    public static IEnumerable<T> Sorted<T>(IEnumerable<T> items, Func<T, EffectLabel> labelOf, EffectOrder order) => order switch
    {
        EffectOrder.ByName => items
            .OrderBy(item => labelOf(item).DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => labelOf(item).FileName, StringComparer.OrdinalIgnoreCase),
        EffectOrder.ByKind => items
            .OrderBy(item => KindOf(labelOf(item)) == Unkinded)
            .ThenBy(item => KindOf(labelOf(item)), StringComparer.OrdinalIgnoreCase)
            .ThenBy(labelOf, NamedFirst),
        _ => items.OrderBy(labelOf, NamedFirst),
    };
}
