using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Lumina.Excel.GeneratedSheets;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed record WeatherEntry(byte Id, string Name);

internal sealed unsafe class WeatherCatalogue(IDataManager data)
{
    private readonly WeatherEntry[] everyWeather = data.GetExcelSheet<Weather>()!
        .Where(weather => weather.RowId is > 0 and <= byte.MaxValue)
        .Select(weather => new WeatherEntry((byte)weather.RowId, weather.Name.RawString))
        .Where(weather => weather.Name.Length > 0)
        .ToArray();

    public IReadOnlyList<WeatherEntry> Everywhere => everyWeather;

    public IReadOnlyList<WeatherEntry> InThisZone()
    {
        var environment = EnvManager.Instance();
        if (environment == null || environment->EnvScene == null)
        {
            return [];
        }

        var zoneIds = environment->EnvScene->WeatherIds.ToArray().Where(id => id != 0).ToHashSet();
        return everyWeather.Where(weather => zoneIds.Contains(weather.Id)).ToArray();
    }
}
