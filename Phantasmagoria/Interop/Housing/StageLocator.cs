using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Interop.Housing;

internal sealed unsafe class StageLocator(IClientState clientState, IPlayerState playerState)
{
    public StageLocation Locate() => StageClassifier.Classify(Read());

    private HousingReading Read()
    {
        var housing = HousingManager.Instance();
        if (!clientState.IsLoggedIn || housing == null)
        {
            return default;
        }

        return new HousingReading(
            IsLoggedIn: true,
            WorldId: playerState.CurrentWorld.RowId,
            TerritoryType: clientState.TerritoryType,
            IsInsideHouse: housing->IsInside(),
            IsInWard: housing->OutdoorTerritory != null,
            Ward: housing->GetCurrentWard(),
            Plot: housing->GetCurrentPlot(),
            Room: housing->GetCurrentRoom(),
            Division: housing->GetCurrentDivision());
    }
}
