using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Furnishing;

// Collision names the game's own collision mesh for the model, where a zone gives it one.
internal sealed record SceneryEntry(string Path, string Zone, string Name, string? Collision = null);

internal enum ScenerySize
{
    Any,
    Small,
    Medium,
    Large,
}

// Every model the game's own zones place, read once from their level files and kept beside the plugin's settings
// until the game's data changes. A scene may only name a model listed here.
internal sealed class SceneryCatalogue
{
    private static readonly string[] Layers = ["bg.lgb", "planevent.lgb", "planlive.lgb", "planmap.lgb"];
    private static readonly string[] LeftOut = ["/bgplate/", "/collision/", "/common/vfx/"];

    private readonly string cacheFile;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    public const float SmallYalms = 3f;
    public const float LargeYalms = 12f;

    private static readonly TimeSpan SavedEvery = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, Vector3?> sizes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, float> largest = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (Vector3 Min, Vector3 Max)?> bounds = new(StringComparer.Ordinal);
    private string version = "unknown";
    private Task? reading;
    private Shelf shelf = new([], [], new Dictionary<string, SceneryEntry>(StringComparer.Ordinal));

    private sealed record Shelf(IReadOnlyList<SceneryEntry> All, IReadOnlyList<string> Zones, Dictionary<string, SceneryEntry> ByPath);

    private sealed record Cached(string Version, List<SceneryEntry> Entries, Dictionary<string, float>? Largest = null, int Layout = 0);

    // Raised when what is kept for each model changes, so an older list is read again.
    private const int CurrentLayout = 2;

    public SceneryCatalogue(string cacheFile, IDataManager data, IPluginLog log)
    {
        this.cacheFile = cacheFile;
        this.data = data;
        this.log = log;
    }

    public bool IsReady { get; private set; }

    public IReadOnlyList<SceneryEntry> All => Begin().All;

    // Each model is measured once, after the list is read, and kept with it. Until then a size filter leaves it out.
    public float Measured => shelf.All.Count == 0 ? 0f : (float)largest.Count / shelf.All.Count;

    public IReadOnlyList<string> Zones => Begin().Zones;

    // Unknown until the catalogue is read: a scene's scenery waits rather than being turned away.
    public bool? Allows(FurnishingModel model)
    {
        var known = Begin().ByPath;
        return !model.IsScenery || !FurnishingModel.IsAScenePath(model.ScenePath) ? false : IsReady ? known.ContainsKey(model.ScenePath!) : null;
    }

    public string NameOf(FurnishingModel model) =>
        model.ScenePath is { } path ? $"{Find(path)?.Name ?? PrettyName(path)}" : "Scenery";

    public SceneryEntry? Find(string path) => Begin().ByPath.GetValueOrDefault(path);

    public string? CollisionOf(string path) => Find(path)?.Collision;

    // The model's own bounds about its origin, for a box where the zone gives it no collision mesh. Read once a model.
    public (Vector3 Min, Vector3 Max)? BoundsOf(string path) => bounds.GetOrAdd(path, ReadBounds);

    private (Vector3 Min, Vector3 Max)? ReadBounds(string path)
    {
        try
        {
            return data.GetFile<MdlFile>(path)?.BoundingBoxes is { Min.Length: >= 3, Max.Length: >= 3 } box
                ? (new Vector3(box.Min[0], box.Min[1], box.Min[2]), new Vector3(box.Max[0], box.Max[1], box.Max[2]))
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Width, height and depth in yalms, read from the model's own bounds.
    public Vector3? SizeOf(string path) => sizes.GetOrAdd(path, Measure);

    // A model whose bounds could not be read has a side of -1 and fits only Any.
    public static bool Fits(float largestSide, ScenerySize size) => size switch
    {
        _ when size != ScenerySize.Any && largestSide < 0 => false,
        ScenerySize.Small => largestSide < SmallYalms,
        ScenerySize.Medium => largestSide is >= SmallYalms and <= LargeYalms,
        ScenerySize.Large => largestSide > LargeYalms,
        _ => true,
    };

    public IEnumerable<SceneryEntry> Search(string text, string? zone, ScenerySize size, int limit) =>
        Begin().All
            .Where(entry => zone is null || entry.Zone == zone)
            .Where(entry => size == ScenerySize.Any || (largest.TryGetValue(entry.Path, out var side) && Fits(side, size)))
            .Where(entry => text.Length == 0 || entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || entry.Path.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(limit);

    private Shelf Begin()
    {
        reading ??= Task.Run(Read);
        return shelf;
    }

    private void Read()
    {
        try
        {
            version = data.GameData.Repositories.TryGetValue("ffxiv", out var repository) ? repository.Version : "unknown";
            var cached = Cache(version);
            var entries = (cached is { Layout: CurrentLayout } ? cached.Entries : Scan()).ConvertAll(entry => entry with { Name = PrettyName(entry.Path) });
            foreach (var (path, side) in cached?.Largest ?? [])
            {
                largest[path] = side;
            }

            shelf = new Shelf(
                entries,
                [.. entries.Select(entry => entry.Zone).Distinct().Order(StringComparer.OrdinalIgnoreCase)],
                entries.DistinctBy(entry => entry.Path, StringComparer.Ordinal).ToDictionary(entry => entry.Path, StringComparer.Ordinal));
            IsReady = true;
            log.Information("The scenery catalogue holds {Count} models from {Zones} zones", entries.Count, shelf.Zones.Count);
            Save();
            MeasureEverything(entries);
        }
        catch (Exception failure)
        {
            log.Error(failure, "The scenery catalogue could not be read");
        }
    }

    private void MeasureEverything(List<SceneryEntry> entries)
    {
        var started = Stopwatch.StartNew();
        var saved = Stopwatch.StartNew();
        var measured = 0;
        foreach (var entry in entries.Where(entry => !largest.ContainsKey(entry.Path)))
        {
            var size = SizeOf(entry.Path);
            largest[entry.Path] = size is { } bounds ? MathF.Max(bounds.X, MathF.Max(bounds.Y, bounds.Z)) : -1f;
            sizes.TryRemove(entry.Path, out _);
            measured++;
            if (saved.Elapsed > SavedEvery)
            {
                Save();
                saved.Restart();
            }
        }

        if (measured > 0)
        {
            Save();
            log.Information("Measured {Count} scenery models in {Seconds:0} s", measured, started.Elapsed.TotalSeconds);
        }
    }

    private void Save()
    {
        if (shelf.All.Count > 0)
        {
            File.WriteAllText(cacheFile, JsonSerializer.Serialize(new Cached(version, [.. shelf.All], new Dictionary<string, float>(largest), CurrentLayout)));
        }
    }

    private Vector3? Measure(string path)
    {
        try
        {
            var bounds = data.GetFile<MdlFile>(path)?.BoundingBoxes;
            return bounds is { Min.Length: >= 3, Max.Length: >= 3 } box
                ? new Vector3(box.Max[0] - box.Min[0], box.Max[1] - box.Min[1], box.Max[2] - box.Min[2])
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private Cached? Cache(string version)
    {
        try
        {
            return File.Exists(cacheFile) && JsonSerializer.Deserialize<Cached>(File.ReadAllText(cacheFile)) is { } cached && cached.Version == version
                ? cached
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private List<SceneryEntry> Scan()
    {
        var found = new Dictionary<string, SceneryEntry>(StringComparer.Ordinal);
        var zones = data.GetExcelSheet<TerritoryType>()
            .Select(row => (Bg: row.Bg.ExtractText(), Zone: row.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty))
            .Where(zone => zone.Bg.Length > 0 && zone.Zone.Length > 0)
            .DistinctBy(zone => zone.Bg);
        foreach (var (bg, zone) in zones)
        {
            var folder = $"bg/{bg[..(bg.LastIndexOf('/') + 1)]}";
            foreach (var layer in Layers)
            {
                if (data.GetFile(folder + layer) is not { } file)
                {
                    continue;
                }

                var collisions = CollisionsIn(folder + layer);
                foreach (var path in ModelPaths(file.Data))
                {
                    if (!found.ContainsKey(path) && FurnishingModel.IsAScenePath(path) && !LeftOut.Any(path.Contains) && data.FileExists(path))
                    {
                        found[path] = new SceneryEntry(path, zone, PrettyName(path), collisions.GetValueOrDefault(path));
                    }
                    else if (found.TryGetValue(path, out var known) && known.Collision is null && collisions.TryGetValue(path, out var collision))
                    {
                        found[path] = known with { Collision = collision };
                    }
                }
            }
        }

        return [.. found.Values.OrderBy(entry => entry.Zone, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)];
    }

    // The collision mesh each placed model is given, where the level names one that exists.
    private Dictionary<string, string> CollisionsIn(string layerFile)
    {
        var collisions = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var instance in data.GetFile<LgbFile>(layerFile)?.Layers.SelectMany(layer => layer.InstanceObjects) ?? [])
            {
                if (instance.Object is LayerCommon.BGInstanceObject part
                    && part.CollisionAssetPath.EndsWith(".pcb", StringComparison.Ordinal)
                    && !collisions.ContainsKey(part.AssetPath)
                    && data.FileExists(part.CollisionAssetPath))
                {
                    collisions[part.AssetPath] = part.CollisionAssetPath;
                }
            }
        }
        catch (Exception failure)
        {
            log.Debug(failure, "The collision in {Layer} could not be read", layerFile);
        }

        return collisions;
    }

    private static IEnumerable<string> ModelPaths(byte[] bytes)
    {
        var text = Encoding.ASCII.GetString(bytes);
        var at = 0;
        while ((at = text.IndexOf(".mdl", at, StringComparison.Ordinal)) >= 0)
        {
            var start = at;
            while (start > 0 && text[start - 1] is >= ' ' and <= '~')
            {
                start--;
            }

            yield return text[start..(at + 4)];
            at += 4;
        }
    }

    // The file names are terse codes, such as s1f0_a3_bed1. The last word, spelt out where it is known, reads best.
    public static string PrettyName(string path)
    {
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var last = stem[(stem.LastIndexOf('_') + 1)..];
        var word = new string([.. last.TakeWhile(char.IsLetter)]);
        var number = last[word.Length..];
        var spelt = SceneryWords.Of(word);
        return spelt is null ? stem : $"{spelt}{(int.TryParse(number, out var count) ? $" {count}" : string.Empty)} ({stem})";
    }
}
