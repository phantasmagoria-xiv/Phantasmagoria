using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Studio;

public static class StageTitle
{
    public static string Of(StageLocation location) => location.Kind switch
    {
        StageKind.Yard => $"Yard of plot {location.Plot + 1}, ward {location.Ward + 1}",
        StageKind.Interior when location.Room > 0 => $"Room {location.Room}, plot {location.Plot + 1}, ward {location.Ward + 1}",
        StageKind.Interior => $"House on plot {location.Plot + 1}, ward {location.Ward + 1}",
        StageKind.Ward => $"Ward {location.Ward + 1}",
        StageKind.Site => "Projection Anchor",
        StageKind.OpenWorld => "Open world",
        _ => "Nowhere",
    };

    public static string ClockOf(float dayTimeSeconds)
    {
        var minutes = (int)(Environment.TimeOfDay.Wrap(dayTimeSeconds) / 60f);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }
}
