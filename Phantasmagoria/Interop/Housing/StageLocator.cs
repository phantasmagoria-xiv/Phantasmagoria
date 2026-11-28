using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Interop.Housing;

internal sealed unsafe class StageLocator(IClientState clientState, IPlayerState playerState, IDataManager data)
{
    private readonly Dictionary<string, uint> zonesByName = data.GetExcelSheet<TerritoryType>()
        .Where(zone => !zone.Name.IsEmpty)
        .GroupBy(zone => zone.Name.ExtractText())
        .ToDictionary(zones => zones.Key, zones => zones.First().RowId);

    private readonly Dictionary<uint, uint> wardZoneByInterior = [];

    public StageLocation Locate() => StageClassifier.Classify(Read());

    // Which copy of a crowded area the player is in. 0 where the area has only one.
    public int Instance => clientState.IsLoggedIn ? (int)clientState.Instance : 0;

    // What the game means the territory for: a town, the open fields, a duty, an inn room and so on.
    public uint? IntendedUse =>
        clientState.IsLoggedIn && data.GetExcelSheet<TerritoryType>().GetRowOrDefault(clientState.TerritoryType) is { } zone
            ? zone.TerritoryIntendedUse.RowId
            : null;

    private HousingReading Read()
    {
        var housing = HousingManager.Instance();
        if (!clientState.IsLoggedIn || housing == null)
        {
            return default;
        }

        var isInside = housing->IsInside();
        return new HousingReading(
            IsLoggedIn: true,
            WorldId: playerState.CurrentWorld.RowId,
            TerritoryType: isInside ? WardZoneOf(DistrictInteriorZone()) : clientState.TerritoryType,
            IsInsideHouse: isInside,
            IsInWard: housing->IsOutside(),
            Ward: housing->GetCurrentWard(),
            Plot: housing->GetCurrentPlot(),
            Room: housing->GetCurrentRoom(),
            Division: housing->GetCurrentDivision());
    }

    // Remodelled houses load a generic interior zone. The original one still tells which district the house stands in.
    private uint DistrictInteriorZone() =>
        HousingManager.GetOriginalHouseTerritoryTypeId() is var original and not 0 ? original : clientState.TerritoryType;

    // Indoors the game is in an interior zone shared by every house of that size, so a house is named by its district's ward zone.
    private uint WardZoneOf(uint interiorZone)
    {
        if (wardZoneByInterior.TryGetValue(interiorZone, out var known))
        {
            return known;
        }

        var name = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(interiorZone)?.Name.ExtractText() ?? string.Empty;
        var wardZone = HousingDistrict.WardZoneOf(name) is { } wardName && zonesByName.TryGetValue(wardName, out var found)
            ? found
            : interiorZone;
        return wardZoneByInterior[interiorZone] = wardZone;
    }
}
