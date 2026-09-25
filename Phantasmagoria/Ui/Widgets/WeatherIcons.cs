using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace Phantasmagoria.Ui.Widgets;

// The little picture the game shows for a weather in its own weather forecasts.
internal sealed class WeatherIcons(IDataManager data, GameIcon icons)
{
    private readonly Dictionary<uint, uint> byWeather = data.GetExcelSheet<Weather>()
        .Where(weather => weather.Icon > 0)
        .ToDictionary(weather => weather.RowId, weather => (uint)weather.Icon);

    public void Draw(uint weatherId, float side) => icons.Draw(byWeather.GetValueOrDefault(weatherId), side);
}
