using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed record SceneryEntry(string Path, string Zone, string Name);

// Every model the game's own zones place, read once from their level files and kept beside the plugin's settings
// until the game's data changes. A scene may only name a model listed here.
internal sealed class SceneryCatalogue
{
    private static readonly string[] Layers = ["bg.lgb", "planevent.lgb", "planlive.lgb", "planmap.lgb"];
    private static readonly string[] LeftOut = ["/bgplate/", "/collision/", "/common/vfx/"];

    private readonly string cacheFile;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly Dictionary<string, Vector3?> sizes = new(StringComparer.Ordinal);
    private Task? reading;
    private Shelf shelf = new([], [], new HashSet<string>(StringComparer.Ordinal));

    private sealed record Shelf(IReadOnlyList<SceneryEntry> All, IReadOnlyList<string> Zones, HashSet<string> Known);

    private sealed record Cached(string Version, List<SceneryEntry> Entries);

    public SceneryCatalogue(string cacheFile, IDataManager data, IPluginLog log)
    {
        this.cacheFile = cacheFile;
        this.data = data;
        this.log = log;
    }

    public bool IsReady { get; private set; }

    public IReadOnlyList<SceneryEntry> All => Begin().All;

    public IReadOnlyList<string> Zones => Begin().Zones;

    // Unknown until the catalogue is read: a scene's scenery waits rather than being turned away.
    public bool? Allows(FurnishingModel model)
    {
        var known = Begin().Known;
        return !model.IsScenery || !FurnishingModel.IsAScenePath(model.ScenePath) ? false : IsReady ? known.Contains(model.ScenePath!) : null;
    }

    public string NameOf(FurnishingModel model) =>
        model.ScenePath is { } path ? $"{Begin().All.FirstOrDefault(entry => entry.Path == path)?.Name ?? PrettyName(path)}" : "Scenery";

    public SceneryEntry? Find(string path) => Begin().All.FirstOrDefault(entry => entry.Path == path);

    // Width, height and depth in yalms, read from the model's own bounds.
    public Vector3? SizeOf(string path)
    {
        if (!sizes.TryGetValue(path, out var size))
        {
            try
            {
                var bounds = data.GetFile<MdlFile>(path)?.BoundingBoxes;
                size = bounds is { Min.Length: >= 3, Max.Length: >= 3 } box
                    ? new Vector3(box.Max[0] - box.Min[0], box.Max[1] - box.Min[1], box.Max[2] - box.Min[2])
                    : null;
            }
            catch (Exception)
            {
                size = null;
            }

            sizes[path] = size;
        }

        return size;
    }

    public IEnumerable<SceneryEntry> Search(string text, string? zone, int limit) =>
        Begin().All
            .Where(entry => zone is null || entry.Zone == zone)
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
            var version = data.GameData.Repositories.TryGetValue("ffxiv", out var repository) ? repository.Version : "unknown";
            var entries = (Cache(version) ?? Scan()).ConvertAll(entry => entry with { Name = PrettyName(entry.Path) });
            if (entries.Count > 0)
            {
                File.WriteAllText(cacheFile, JsonSerializer.Serialize(new Cached(version, entries)));
            }

            shelf = new Shelf(
                entries,
                [.. entries.Select(entry => entry.Zone).Distinct().Order(StringComparer.OrdinalIgnoreCase)],
                entries.Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal));
            IsReady = true;
            log.Information("The scenery catalogue holds {Count} models from {Zones} zones", entries.Count, shelf.Zones.Count);
        }
        catch (Exception failure)
        {
            log.Error(failure, "The scenery catalogue could not be read");
        }
    }

    private List<SceneryEntry>? Cache(string version)
    {
        try
        {
            return File.Exists(cacheFile) && JsonSerializer.Deserialize<Cached>(File.ReadAllText(cacheFile)) is { } cached && cached.Version == version
                ? cached.Entries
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

                foreach (var path in ModelPaths(file.Data))
                {
                    if (!found.ContainsKey(path) && FurnishingModel.IsAScenePath(path) && !LeftOut.Any(path.Contains) && data.FileExists(path))
                    {
                        found[path] = new SceneryEntry(path, zone, PrettyName(path));
                    }
                }
            }
        }

        return [.. found.Values.OrderBy(entry => entry.Zone, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)];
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
