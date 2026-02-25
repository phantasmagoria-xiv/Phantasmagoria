using FFXIVClientStructs.FFXIV.Client.Game;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Interop.Housing;

// Asks the game which estates the logged-in character holds. To be called on the framework thread while a character is logged in;
// what it returns is the game's word untouched, and OwnedEstates decides what of it is a house.
internal static unsafe class EstateReader
{
    private const int SharedEstates = 2;

    public static IReadOnlyList<EstateReading> Read()
    {
        try
        {
            if (HousingManager.Instance() == null)
            {
                return [];
            }

            var readings = new List<EstateReading>
            {
                Reading(EstateKind.Personal, HousingManager.GetOwnedHouseId(EstateType.PersonalEstate)),
                Reading(EstateKind.FreeCompany, HousingManager.GetOwnedHouseId(EstateType.FreeCompanyEstate)),
                Reading(EstateKind.Apartment, HousingManager.GetOwnedHouseId(EstateType.ApartmentRoom)),
            };
            for (var index = 0; index < SharedEstates; index++)
            {
                readings.Add(Reading(EstateKind.Shared, HousingManager.GetOwnedHouseId(EstateType.SharedEstate, index)));
            }

            return readings;
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static EstateReading Reading(EstateKind kind, HouseId house) => new(
        kind,
        house.Id,
        house.WorldId,
        house.TerritoryTypeId,
        house.WardIndex,
        house.IsApartment ? -1 : house.PlotIndex,
        house.IsApartment,
        house.RoomNumber);
}
