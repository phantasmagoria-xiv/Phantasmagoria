namespace Phantasmagoria.Core.Stages;

public enum StageKind
{
    None,
    OpenWorld,
    Ward,
    Yard,
    Interior,
    Site,
}

public readonly record struct StageLocation(
    StageKind Kind,
    uint WorldId,
    uint TerritoryType,
    int Ward,
    int Plot,
    int Room,
    int Division)
{
    public static readonly StageLocation Nowhere = new(StageKind.None, 0, 0, -1, -1, -1, 0);

    public bool IsInSameWardAs(StageLocation other) =>
        Kind is StageKind.Ward or StageKind.Yard
        && other.Kind is StageKind.Ward or StageKind.Yard
        && WorldId == other.WorldId
        && TerritoryType == other.TerritoryType
        && Ward == other.Ward;
}
