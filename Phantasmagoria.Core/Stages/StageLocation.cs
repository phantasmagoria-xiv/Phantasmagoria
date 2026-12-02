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

    // Where a Projection Anchor may stand: the open world, and a housing ward's streets.
    public bool TakesAnchors => Kind is StageKind.OpenWorld or StageKind.Site or StageKind.Ward;

    // A housing district's copies are its wards, so on its streets the ward stands for the instance, counted from 1.
    public int InstanceWith(int instance) => Kind == StageKind.Ward ? Ward + 1 : instance;

    public bool IsInSameWardAs(StageLocation other) =>
        Kind is StageKind.Ward or StageKind.Yard
        && other.Kind is StageKind.Ward or StageKind.Yard
        && WorldId == other.WorldId
        && TerritoryType == other.TerritoryType
        && Ward == other.Ward;
}
