using System.Text.Json;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Interop.Effects;

internal sealed record ZoneEffect(string Path, List<string> Zones);

// Every effect the game's own zones place, read from their level files and kept beside the plugin's settings until the
// game's data changes. Most are not in the level files themselves but in the shared groups they place, such as a torch
// with its flame, so those are opened too.
internal sealed class ZoneEffects
{
    public const string FileName = "zone-effects.json";

    private static readonly string[] Layers = ["bg.lgb", "planevent.lgb", "planlive.lgb", "planmap.lgb"];

    private readonly string cacheFile;
    private readonly IDataManager data;
    private readonly IPluginLog log;

    private sealed record Cached(string Version, List<ZoneEffect> Effects);

    public ZoneEffects(string cacheFile, IDataManager data, IPluginLog log)
    {
        this.cacheFile = cacheFile;
        this.data = data;
        this.log = log;
    }

    // At once when they were read before for this version of the game. Otherwise once they have been, off the framework thread.
    public void Read(Action<IReadOnlyList<ZoneEffect>> whenRead)
    {
        var version = data.GameData.Repositories.TryGetValue("ffxiv", out var repository) ? repository.Version : "unknown";
        if (Cache(version) is { } cached)
        {
            whenRead(cached);
            return;
        }

        Task.Run(() =>
        {
            try
            {
                var effects = Scan();
                log.Information("The game's zones place {Count} effects", effects.Count);
                File.WriteAllText(cacheFile, JsonSerializer.Serialize(new Cached(version, effects)));
                whenRead(effects);
            }
            catch (Exception failure)
            {
                log.Error(failure, "The effects the game's zones place could not be read");
            }
        });
    }

    private List<ZoneEffect>? Cache(string version)
    {
        try
        {
            return File.Exists(cacheFile) && JsonSerializer.Deserialize<Cached>(File.ReadAllText(cacheFile)) is { } cached && cached.Version == version
                ? cached.Effects
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private List<ZoneEffect> Scan()
    {
        var found = new Dictionary<string, ZoneEffect>(StringComparer.Ordinal);
        var inGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var zones = data.GetExcelSheet<TerritoryType>()
            .Select(row => (Bg: row.Bg.ExtractText(), Zone: row.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty))
            .Where(zone => zone.Bg.Length > 0 && zone.Zone.Length > 0)
            .DistinctBy(zone => zone.Bg);
        foreach (var (bg, zone) in zones)
        {
            var folder = $"bg/{bg[..(bg.LastIndexOf('/') + 1)]}";
            foreach (var layer in Layers)
            {
                foreach (var path in EffectsIn(Level(folder + layer), inGroups))
                {
                    if (!found.TryGetValue(path, out var known))
                    {
                        found[path] = new ZoneEffect(path, [zone]);
                    }
                    else if (!known.Zones.Contains(zone))
                    {
                        known.Zones.Add(zone);
                    }
                }
            }
        }

        return [.. found.Values.OrderBy(effect => effect.Path, StringComparer.Ordinal)];
    }

    private IEnumerable<LayerCommon.InstanceObject> Level(string path)
    {
        try
        {
            return data.GetFile<LgbFile>(path)?.Layers.SelectMany(layer => layer.InstanceObjects) ?? [];
        }
        catch (Exception failure)
        {
            log.Debug(failure, "The level file {Path} could not be read", path);
            return [];
        }
    }

    private IEnumerable<string> EffectsIn(IEnumerable<LayerCommon.InstanceObject> placed, Dictionary<string, List<string>> inGroups)
    {
        foreach (var instance in placed)
        {
            if (instance.Object is LayerCommon.VFXInstanceObject effect && EffectName.FromPath(effect.AssetPath) is { Family: EffectFamily.Zone })
            {
                yield return effect.AssetPath;
            }
            else if (instance.Object is LayerCommon.SharedGroupInstanceObject group)
            {
                foreach (var path in Group(group.AssetPath, inGroups))
                {
                    yield return path;
                }
            }
        }
    }

    private List<string> Group(string path, Dictionary<string, List<string>> inGroups)
    {
        if (inGroups.TryGetValue(path, out var known))
        {
            return known;
        }

        // Marked as read before it is, so a group that places itself ends there.
        inGroups[path] = [];
        try
        {
            var placed = data.GetFile<SgbFile>(path)?.LayerGroups.SelectMany(group => group.Layers).SelectMany(layer => layer.InstanceObjects) ?? [];
            return inGroups[path] = [.. EffectsIn(placed, inGroups).Distinct()];
        }
        catch (Exception failure)
        {
            log.Debug(failure, "The shared group {Path} could not be read", path);
            return [];
        }
    }
}
