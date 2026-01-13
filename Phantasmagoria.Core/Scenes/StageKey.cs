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

    public static string HouseOf(StageLocation location) => $"{WardOf(location)}-plot{location.Plot}";

    public static string WardOf(StageLocation location) =>
        $"world{location.WorldId}-territory{location.TerritoryType}-ward{location.Ward}";
}
