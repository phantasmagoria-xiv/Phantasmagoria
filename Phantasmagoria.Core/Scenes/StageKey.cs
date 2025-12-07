using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

public static class StageKey
{
    public static string? For(StageLocation location) => location.Kind switch
    {
        StageKind.Yard => $"{HouseOf(location)}-yard",
        StageKind.Interior => $"{HouseOf(location)}-room{location.Room}",
        _ => null,
    };

    private static string HouseOf(StageLocation location) =>
        $"world{location.WorldId}-territory{location.TerritoryType}-ward{location.Ward}-plot{location.Plot}";
}
