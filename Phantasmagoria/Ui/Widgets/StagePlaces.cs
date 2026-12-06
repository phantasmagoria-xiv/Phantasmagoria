using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Widgets;

// The names the game gives worlds and places, read once each, and the game's map opened at a stage.
internal sealed class StagePlaces(IDataManager data, IGameGui gameGui, Func<uint> currentWorld)
{
    private readonly Dictionary<int, string?> worlds = [];
    private readonly Dictionary<int, string?> places = [];

    public string Where(StageEntry entry) => StagePhrases.Where(entry, WorldOf(entry.WorldId), PlaceOf(entry.TerritoryType));

    public string? WorldOf(int worldId)
    {
        if (!worlds.TryGetValue(worldId, out var name))
        {
            name = worldId > 0 ? data.GetExcelSheet<World>().GetRowOrDefault((uint)worldId)?.Name.ExtractText() : null;
            worlds[worldId] = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        return worlds[worldId];
    }

    public string? PlaceOf(int territoryType)
    {
        if (!places.TryGetValue(territoryType, out var name))
        {
            name = territoryType > 0
                ? data.GetExcelSheet<TerritoryType>().GetRowOrDefault((uint)territoryType)?.PlaceName.ValueNullable?.Name.ExtractText()
                : null;
            places[territoryType] = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        return places[territoryType];
    }

    public string? WhyNoMap(StageEntry entry) => YourStages.MapPoint(entry) is null ? "Map position unknown." : null;

    // Opens the map with a flag on the stage, and says so when it's on another world, where the flag can't take the player.
    public string? ShowOnMap(StageEntry entry)
    {
        if (YourStages.MapPoint(entry) is not { } point || data.GetExcelSheet<TerritoryType>().GetRowOrDefault(point.TerritoryType) is not { } territory)
        {
            return "Map position unknown.";
        }

        var link = new MapLinkPayload(point.TerritoryType, territory.Map.RowId, point.RawX, point.RawZ);
        if (!gameGui.OpenMapWithMapLink(link))
        {
            return "Couldn't open the map. Try again.";
        }

        var here = currentWorld();
        return here != 0 && entry.WorldId > 0 && here != entry.WorldId ? $"On {WorldOf(entry.WorldId) ?? "another world"}." : null;
    }
}
