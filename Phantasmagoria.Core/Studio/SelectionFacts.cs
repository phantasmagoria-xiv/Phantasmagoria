using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What the inspector needs to know about the chosen items before it shows anything.
public sealed record SelectionFacts(int Furnishings, int Lights, int Effects, string? SharedGroup, bool AnyIsGrouped)
{
    public static readonly SelectionFacts Nothing = new(0, 0, 0, null, false);

    public int Zones { get; init; }

    // The zone every chosen furnishing, light and effect belongs to, when they all belong to the same one.
    public Guid? SharedZone { get; init; }

    public bool AnyIsZoned { get; init; }

    public bool CanBeZoned => Furnishings + Lights + Effects > 0;

    public int Count => Furnishings + Lights + Effects + Zones;

    public bool IsEmpty => Count == 0;

    public bool IsSingle => Count == 1;

    public bool CanTurn => Count > 0;

    public bool CanScale => IsSingle && Lights == 0;

    public string Describe() => Count switch
    {
        0 => "Nothing selected",
        1 => Furnishings == 1 ? "1 furnishing" : Lights == 1 ? "1 light" : Zones == 1 ? "1 zone" : "1 effect",
        _ => string.Join(", ", new[] { Counted(Furnishings, "furnishing"), Counted(Lights, "light"), Counted(Effects, "effect"), Counted(Zones, "zone") }.OfType<string>()),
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
            .Concat(chosen.Zones.Select(item => item.Group))
            .Distinct()
            .ToArray();
        var zones = chosen.Furnishings.Select(item => item.Zone)
            .Concat(chosen.Lights.Select(item => item.Zone))
            .Concat(chosen.Effects.Select(item => item.Zone))
            .Distinct()
            .ToArray();
        return new SelectionFacts(
            chosen.Furnishings.Count,
            chosen.Lights.Count,
            chosen.Effects.Count,
            groups is [{ } only] ? only : null,
            groups.Any(group => group is not null))
        {
            Zones = chosen.Zones.Count,
            SharedZone = zones is [{ } onlyZone] ? onlyZone : null,
            AnyIsZoned = zones.Any(zone => zone is not null),
        };
    }

    private static string? Counted(int count, string noun) => count switch
    {
        0 => null,
        1 => $"1 {noun}",
        _ => $"{count} {noun}s",
    };
}
