using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Environment.Borrowed;

namespace Phantasmagoria.Interop.Atmosphere;

// The looks of every zone's weathers, read from the game's own data: each zone's level names its environment file,
// and each file's sections are the weathers it can draw. Read once, off the game's thread, the first time asked;
// a file that does not read cleanly offers nothing. Nothing is loaded into the game.
internal sealed partial class BorrowedLooks(IDataManager data, IPluginLog log)
{
    private const int MostFilesKept = 96;

    // Open country and towns name a shared file before duties and instances do.
    private static readonly uint[] NamedFirst = [1, 0, 13];

    private readonly ConcurrentDictionary<string, IReadOnlyList<EnvWeather>> files = new(StringComparer.OrdinalIgnoreCase);
    private Task? reading;
    private LookCatalogue? catalogue;

    public LookCatalogue? Catalogue
    {
        get
        {
            reading ??= Task.Run(Read);
            return catalogue;
        }
    }

    public EnvironmentOverride? Look(BorrowableLook look, float daySeconds, bool withTheHour) =>
        Weather(look.File, look.WeatherId) is { } weather ? BorrowedLook.From(weather, daySeconds, withTheHour) : null;

    public EnvWeather? Weather(string file, uint weatherId) =>
        SectionsOf(file).FirstOrDefault(section => section.WeatherId == weatherId);

    // The zone the player stands in, its environment file and the weather the game is drawing, for comparing a
    // borrowed look with the real one.
    public unsafe (uint Territory, string? File, uint Weather) Here()
    {
        var game = GameMain.Instance();
        var territory = game == null ? 0u : game->CurrentTerritoryTypeId;
        var level = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.Bg.ExtractText() ?? string.Empty;
        var environment = EnvManager.Instance();
        return (territory, level.Length > 0 ? FileNamedBy(level) : null, environment == null ? 0u : environment->ActiveWeather);
    }

    public IReadOnlyList<EnvWeather> SectionsOf(string file)
    {
        if (files.TryGetValue(file, out var known))
        {
            return known;
        }

        var read = data.GetFile(file) is { } found ? EnvSetFile.Read(found.Data) : [];
        if (files.Count >= MostFilesKept)
        {
            files.Clear();
        }

        files[file] = read;
        return read;
    }

    private void Read()
    {
        try
        {
            var weathers = data.GetExcelSheet<Weather>();
            var zones = data.GetExcelSheet<TerritoryType>()
                .Where(territory => territory.PlaceName.RowId != 0 && territory.Bg.ExtractText().Length > 0)
                .OrderBy(territory => Array.IndexOf(NamedFirst, territory.TerritoryIntendedUse.RowId) is var at && at >= 0 ? at : NamedFirst.Length)
                .ThenBy(territory => territory.RowId)
                .Select(territory => (Territory: territory, File: FileNamedBy(territory.Bg.ExtractText())))
                .Where(zone => zone.File is not null)
                .Select(zone => new ZoneWithLooks(
                    zone.Territory.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty,
                    zone.Territory.PlaceNameRegion.ValueNullable?.Name.ExtractText() ?? string.Empty,
                    zone.File!))
                .ToList();

            var built = LookCatalogue.Build(
                zones,
                file => EnvSetFile.Read(data.GetFile(file)?.Data ?? []).Select(section => section.WeatherId).ToArray(),
                weather => weathers.GetRowOrDefault(weather)?.Name.ExtractText());
            catalogue = built;
            log.Information("Found {Looks} looks to borrow in {Zones} zones", built.Looks.Count, zones.Count);
        }
        catch (Exception failure)
        {
            log.Warning(failure, "Could not read the zones' environment files. No looks can be borrowed");
            catalogue = new LookCatalogue([]);
        }
    }

    private string? FileNamedBy(string level) =>
        data.GetFile($"bg/{level}.lvb") is { } file && EnvironmentPath().Match(Encoding.ASCII.GetString(file.Data)) is { Success: true } found
            ? found.Value
            : null;

    [GeneratedRegex(@"bgcommon/env/[\x21-\x7e]+?\.envb")]
    private static partial Regex EnvironmentPath();
}
