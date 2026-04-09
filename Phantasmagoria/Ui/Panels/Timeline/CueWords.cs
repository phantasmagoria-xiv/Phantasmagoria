using Dalamud.Interface;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Ui.Studio;

namespace Phantasmagoria.Ui.Panels.Timeline;

// A cue's tracks and values in the words of the stage they play on: its lights and furnishings by name, its weathers by theirs.
internal sealed class CueWords(Workbench bench, WeatherCatalogue weathers)
{
    private Scene? namedFor;
    private Dictionary<Guid, string> labels = [];

    public string? LabelOf(Guid item)
    {
        if (!ReferenceEquals(namedFor, bench.Scene))
        {
            namedFor = bench.Scene;
            labels = bench.Outline.ToDictionary(entry => entry.Id, entry => entry.Label);
        }

        return labels.GetValueOrDefault(item);
    }

    public string NameOf(CueTarget target) => CueTargetNames.Of(target, LabelOf);

    public string Describe(CueTarget target, CueValue value) => target.Channel switch
    {
        EnvironmentChannel.Weather => WeatherNamed(value.Choice),
        EnvironmentChannel.SkyTexture => $"Sky {value.Choice}",
        _ => CueTargetNames.Describe(target, value),
    };

    public string WeatherNamed(uint id) => weathers.Everywhere.FirstOrDefault(weather => weather.Id == id)?.Name ?? $"Weather {id}";

    public static FontAwesomeIcon IconOf(CueTarget target) => target.Kind switch
    {
        CueTargetKind.Environment => FontAwesomeIcon.Cloud,
        CueTargetKind.LightIntensity => FontAwesomeIcon.Lightbulb,
        CueTargetKind.LightColour => FontAwesomeIcon.Palette,
        CueTargetKind.HouseLights => FontAwesomeIcon.Home,
        _ => FontAwesomeIcon.Eye,
    };
}
