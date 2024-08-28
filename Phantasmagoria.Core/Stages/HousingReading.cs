namespace Phantasmagoria.Core.Stages;

public readonly record struct HousingReading(
    bool IsLoggedIn,
    uint WorldId,
    uint TerritoryType,
    bool IsInsideHouse,
    bool IsInWard,
    int Ward,
    int Plot,
    int Room,
    int Division);
