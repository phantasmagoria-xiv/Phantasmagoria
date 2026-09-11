using Dalamud.Interface;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Studio;

namespace Phantasmagoria.Ui.Panels.Timeline;

// A cue's tracks and values in the words of the stage they play on: its lights and furnishings by name, its weathers by theirs,
// and a furnishing's states by what its model calls them.
internal sealed class CueWords(Workbench bench, WeatherCatalogue weathers, FurnishingCatalogue furnishings)
{
    private Scene? namedFor;
    private Dictionary<Guid, string> labels = [];
    private Dictionary<Guid, FurnishingStates> states = [];

    public string? LabelOf(Guid item)
    {
        ReadTheScene();
        return labels.GetValueOrDefault(item);
    }

    // Nothing for an item that is not a furnishing of this scene, or whose model has no states.
    public FurnishingStates StatesOf(Guid furnishing)
    {
        ReadTheScene();
        return states.GetValueOrDefault(furnishing, FurnishingStates.None);
    }

    public string StateNamed(CueTarget target, int state) => StatesOf(target.Item).NameOf(state);

    public string NameOf(CueTarget target) => CueTargetNames.Of(target, LabelOf);

    public string Describe(CueTarget target, CueValue value) => target.Kind == CueTargetKind.FurnishingState ? StateNamed(target, value.AsState) : target.Channel switch
    {
        EnvironmentChannel.Weather => WeatherNamed(value.Choice),
        EnvironmentChannel.SkyTexture => $"Sky {value.Choice}",
        _ => CueTargetNames.Describe(target, value),
    };

    public string WeatherNamed(uint id) => weathers.Everywhere.FirstOrDefault(weather => weather.Id == id)?.Name ?? $"Weather {id}";

    private void ReadTheScene()
    {
        if (ReferenceEquals(namedFor, bench.Scene))
        {
            return;
        }

        namedFor = bench.Scene;
        labels = bench.Outline.ToDictionary(entry => entry.Id, entry => entry.Label);
        states = namedFor.Furnishings.ToDictionary(furnishing => furnishing.Id, furnishing => furnishings.StatesOf(furnishing.Model));
    }

    public static FontAwesomeIcon IconOf(CueTarget target) => target.Kind switch
    {
        CueTargetKind.Environment => FontAwesomeIcon.Cloud,
        CueTargetKind.LightIntensity => FontAwesomeIcon.Lightbulb,
        CueTargetKind.LightColour => FontAwesomeIcon.Palette,
        CueTargetKind.HouseLights => FontAwesomeIcon.Home,
        CueTargetKind.FurnishingState => FontAwesomeIcon.ToggleOn,
        CueTargetKind.ZoneEnvironment or CueTargetKind.ZoneStrength => FontAwesomeIcon.Bullseye,
        CueTargetKind.ZoneCentre => FontAwesomeIcon.ArrowsAlt,
        CueTargetKind.ZoneExtent => FontAwesomeIcon.ExpandArrowsAlt,
        CueTargetKind.EffectTint => FontAwesomeIcon.FillDrip,
        CueTargetKind.EffectFire => FontAwesomeIcon.Bolt,
        _ => FontAwesomeIcon.Eye,
    };
}
