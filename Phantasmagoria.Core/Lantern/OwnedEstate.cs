namespace Phantasmagoria.Core.Lantern;

public enum EstateKind
{
    Personal,
    Apartment,
    FreeCompany,
    Shared,
}

// What the game says about one estate of the logged-in character, before any of it is believed.
public readonly record struct EstateReading(EstateKind Kind, ulong HouseId, uint WorldId, uint TerritoryType, int Ward, int Plot, bool IsApartment, int Room);

public sealed record OwnedEstate(EstateKind Kind, HouseAddress House)
{
    public string KindOnTheWire => Kind switch
    {
        EstateKind.Personal => "personal",
        EstateKind.Apartment => "apartment",
        EstateKind.FreeCompany => "free_company",
        EstateKind.Shared => "shared",
        _ => "personal",
    };
}

public static class OwnedEstates
{
    private const ulong NoHouse = ulong.MaxValue;
    private const uint NoWorld = ushort.MaxValue;
    private const int WardsInADistrict = 60;
    private const int PlotsInAWard = 60;
    public const int MostVouchedFor = 8;

    // An apartment is a room of a building many share, and a venue has no address for one, so it cannot be vouched for.
    public static OwnedEstate? Believed(EstateReading reading)
    {
        var isAHouse = reading.HouseId is not (0 or NoHouse)
            && reading is { IsApartment: false, WorldId: > 0 and < NoWorld, TerritoryType: > 0 and < ushort.MaxValue }
            && reading.Kind != EstateKind.Apartment
            && reading.Ward is >= 0 and < WardsInADistrict
            && reading.Plot is >= 0 and < PlotsInAWard;

        return isAHouse
            ? new OwnedEstate(reading.Kind, new HouseAddress((int)reading.WorldId, (int)reading.TerritoryType, reading.Ward, reading.Plot))
            : null;
    }

    // One entry for each house, the character's own before those it merely shares.
    public static IReadOnlyList<OwnedEstate> ToVouchFor(IEnumerable<EstateReading> readings) =>
        [.. readings
            .Select(Believed)
            .OfType<OwnedEstate>()
            .OrderBy(estate => estate.Kind)
            .DistinctBy(estate => estate.House)
            .Take(MostVouchedFor)];
}
