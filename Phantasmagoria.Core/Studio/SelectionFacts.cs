using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What the inspector needs to know about the chosen items before it shows anything.
public sealed record SelectionFacts(int Furnishings, int Lights, int Effects, string? SharedGroup, bool AnyIsGrouped)
{
    public static readonly SelectionFacts Nothing = new(0, 0, 0, null, false);

    public int Count => Furnishings + Lights + Effects;

    public bool IsEmpty => Count == 0;

    public bool IsSingle => Count == 1;

    public bool CanTurn => Count > 1 || Furnishings + Lights == 1;

    public bool CanScale => IsSingle && Furnishings == 1;

    public string Describe() => Count switch
    {
        0 => "Nothing selected",
        1 => Furnishings == 1 ? "1 furnishing" : Lights == 1 ? "1 light" : "1 effect",
        _ => string.Join(", ", new[] { Counted(Furnishings, "furnishing"), Counted(Lights, "light"), Counted(Effects, "effect") }.OfType<string>()),
    };

    public static SelectionFacts Of(Scene scene, IReadOnlySet<Guid> ids)
    {
        if (ids.Count == 0)
        {
            return Nothing;
        }

        var chosen = scene.Only(ids);
        var groups = chosen.Furnishings.Select(item => item.Group)
            .Concat(chosen.Lights.Select(item => item.Group))
            .Concat(chosen.Effects.Select(item => item.Group))
            .Distinct()
            .ToArray();
        return new SelectionFacts(
            chosen.Furnishings.Count,
            chosen.Lights.Count,
            chosen.Effects.Count,
            groups is [{ } only] ? only : null,
            groups.Any(group => group is not null));
    }

    private static string? Counted(int count, string noun) => count switch
    {
        0 => null,
        1 => $"1 {noun}",
        _ => $"{count} {noun}s",
    };
}
