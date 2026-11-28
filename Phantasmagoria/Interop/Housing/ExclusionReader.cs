using System.Numerics;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Interop.Housing;

// The places of the open world that Projection Anchors keep clear of, read from the game's own sheets where the plugin
// runs: aetherytes and aethernet shards from the aetheryte sheet, and the NPCs who serve players (anyone with a title or a
// shop) from the level sheet. Each territory is read once, away from the frame, and kept.
internal sealed class ExclusionReader(IDataManager data, IPluginLog log)
{
    // The game's level entries of this type place an event NPC.
    private const byte PlacesAnNpc = 8;

    private static readonly (uint From, uint To)[] Shops =
    [
        (0x40000, 0x4FFFF),
        (0x1B0000, 0x1BFFFF),
    ];

    private readonly Dictionary<uint, ExclusionZones> known = [];
    private (uint Territory, Task<ExclusionZones> Reading)? reading;

    // Nothing until the territory has been read. The editor waits for it before an anchor is set down.
    public ExclusionZones? For(uint territoryType)
    {
        if (territoryType == 0)
        {
            return ExclusionZones.None;
        }

        if (known.TryGetValue(territoryType, out var zones))
        {
            return zones;
        }

        if (reading is { Reading.IsCompleted: true } done)
        {
            reading = null;
            known[done.Territory] = done.Reading.IsCompletedSuccessfully ? done.Reading.Result : new ExclusionZones(done.Territory, []);
            if (!done.Reading.IsCompletedSuccessfully)
            {
                log.Warning("The places to keep clear in territory {Territory} couldn't be read", done.Territory);
            }

            return known.GetValueOrDefault(territoryType);
        }

        reading ??= (territoryType, Task.Run(() => Read(territoryType)));
        return null;
    }

    private ExclusionZones Read(uint territoryType)
    {
        var zones = new List<ExclusionZone>();
        foreach (var aetheryte in data.GetExcelSheet<Aetheryte>())
        {
            if (aetheryte.Territory.RowId != territoryType || aetheryte.Level.Count == 0 || aetheryte.Level[0].ValueNullable is not { } level)
            {
                continue;
            }

            zones.Add(aetheryte.IsAetheryte
                ? new ExclusionZone(new Vector2(level.X, level.Z), ExclusionZone.AroundAnAetheryte, "an aetheryte")
                : new ExclusionZone(new Vector2(level.X, level.Z), ExclusionZone.AroundAShard, "an aethernet shard"));
        }

        var residents = data.GetExcelSheet<ENpcResident>();
        var npcs = data.GetExcelSheet<ENpcBase>();
        foreach (var level in data.GetExcelSheet<Level>())
        {
            if (level.Type != PlacesAnNpc || level.Territory.RowId != territoryType)
            {
                continue;
            }

            var npc = level.Object.RowId;
            var hasATitle = residents.GetRowOrDefault(npc) is { } resident && !resident.Title.IsEmpty;
            var keepsAShop = npcs.GetRowOrDefault(npc) is { } basis && basis.ENpcData.Any(entry => Shops.Any(range => entry.RowId >= range.From && entry.RowId <= range.To));
            if (hasATitle || keepsAShop)
            {
                zones.Add(new ExclusionZone(new Vector2(level.X, level.Z), ExclusionZone.AroundAnNpc, "an NPC who serves players"));
            }
        }

        return new ExclusionZones(territoryType, zones);
    }
}
