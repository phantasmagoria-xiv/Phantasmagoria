using System.Numerics;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Studio;

public enum LookGroup
{
    Fog,
    Ambient,
    Sky,
    Sun,
    Stars,
    Clouds,
    Rain,
    Particles,
    Wind,
    Time,
    Weather,
    Grade,
    Effects,
}

// The environment as it is being tuned: every group keeps its values whether or not it is switched on,
// and only the groups switched on are written into the scene. Time, weather and weather effects are not switched
// with the rest: they are the game's own unless chosen.
public sealed class EnvironmentDesk
{
    public static readonly IReadOnlyList<LookGroup> LookGroups =
        [.. Enum.GetValues<LookGroup>().Where(group => group is not (LookGroup.Time or LookGroup.Weather or LookGroup.Effects))];

    private readonly HashSet<LookGroup> switchedOn = [];
    private EnvironmentOverride written = EnvironmentOverride.Nothing;

    public EnvironmentSample Draft { get; set; } = new(
        new FogLook(new Vector4(0.6f, 0.1f, 0.1f, 1f), Distance: 30f, Thickness: 1f, Opacity: 0.5f),
        new AmbientLook(new Vector3(0.3f, 0.2f, 0.5f), Saturation: 1f),
        SkyTextureId: 0);

    public float DayTimeSeconds { get; set; }

    public byte? WeatherId { get; set; }

    public WeatherEffectsLook Effects { get; set; } = new();

    // Where the look was taken from. Written with it only while something else is.
    public LookSource? Source { get; set; }

    public int SwitchedOnCount => switchedOn.Count;

    public bool IsOn(LookGroup group) => switchedOn.Contains(group);

    public bool IsOn(LookLayer layer) => LookLayers.GroupsOf(layer).Any(IsOn);

    // Switching a layer on leaves ambient light as it was: no weather brings it, so it is only ever the host's own.
    public void Switch(LookLayer layer, bool on)
    {
        foreach (var group in LookLayers.GroupsOf(layer).Where(group => !on || group != LookGroup.Ambient))
        {
            Switch(group, on);
        }
    }

    // One layer's values from another look, switched on as that look sets them. Every other group stays as it was.
    public void Take(LookLayer layer, EnvironmentOverride from)
    {
        var only = LookLayers.Take(EnvironmentOverride.Nothing, from, layer);
        var covered = LookLayers.GroupsOf(layer).Where(group => group != LookGroup.Ambient || only.Ambient is not null).ToHashSet();
        var keptOn = switchedOn.Where(group => !covered.Contains(group)).ToList();
        var source = Source;
        Wear(only);
        foreach (var group in keptOn)
        {
            Switch(group, true);
        }

        Source = source;
    }

    public void Switch(LookGroup group, bool on)
    {
        if (on)
        {
            switchedOn.Add(group);
        }
        else
        {
            switchedOn.Remove(group);
        }
    }

    public void SwitchEveryLook(bool on)
    {
        foreach (var group in LookGroups)
        {
            Switch(group, on);
        }
    }

    public void SwitchEverythingOff() => switchedOn.Clear();

    public void CopyTheRealWorld(EnvironmentSample real, float realDayTimeSeconds) =>
        (Draft, DayTimeSeconds) = (real, realDayTimeSeconds);

    public void Wear(EnvironmentSample look)
    {
        Draft = look;
        SwitchEveryLook(true);
        Switch(LookGroup.Effects, false);
        Source = null;
    }

    // The groups the channels set are taken and switched on. The other look groups are switched off and keep their values.
    // The weather effects and where the look came from are taken as they are.
    public void Wear(EnvironmentOverride channels)
    {
        Draft = new EnvironmentSample(
            channels.Fog ?? Draft.Fog,
            channels.Ambient ?? Draft.Ambient,
            channels.SkyTextureId ?? Draft.SkyTextureId,
            channels.Sun ?? Draft.Sun,
            channels.Stars ?? Draft.Stars,
            channels.Clouds ?? Draft.Clouds,
            channels.Rain ?? Draft.Rain,
            channels.Particles ?? Draft.Particles,
            channels.Wind ?? Draft.Wind,
            channels.Grade ?? Draft.Grade);

        Switch(LookGroup.Fog, channels.Fog is not null);
        Switch(LookGroup.Ambient, channels.Ambient is not null);
        Switch(LookGroup.Sky, channels.SkyTextureId is not null);
        Switch(LookGroup.Sun, channels.Sun is not null);
        Switch(LookGroup.Stars, channels.Stars is not null);
        Switch(LookGroup.Clouds, channels.Clouds is not null);
        Switch(LookGroup.Rain, channels.Rain is not null);
        Switch(LookGroup.Particles, channels.Particles is not null);
        Switch(LookGroup.Wind, channels.Wind is not null);
        Switch(LookGroup.Grade, channels.Grade is not null);
        Effects = channels.WeatherEffects ?? Effects;
        Switch(LookGroup.Effects, channels.WeatherEffects is not null);
        Source = channels.Source;
    }

    // The scene changed under the desk (an undo, another stage, a host's edit): the desk shows what the scene now holds.
    public void Follow(EnvironmentOverride inTheScene)
    {
        if (inTheScene == written)
        {
            return;
        }

        written = inTheScene;
        Wear(inTheScene);
        Switch(LookGroup.Time, inTheScene.DayTimeSeconds is not null);
        Switch(LookGroup.Weather, inTheScene.WeatherId is not null);
        DayTimeSeconds = inTheScene.DayTimeSeconds ?? DayTimeSeconds;
        WeatherId = inTheScene.WeatherId ?? WeatherId;
    }

    public EnvironmentOverride Composed()
    {
        var composed = Channels();
        return composed.IsEmpty || Source is null ? composed : composed with { Source = Source };
    }

    private EnvironmentOverride Channels() => new(
        IsOn(LookGroup.Fog) ? Draft.Fog : null,
        IsOn(LookGroup.Ambient) ? Draft.Ambient : null,
        IsOn(LookGroup.Sky) ? Draft.SkyTextureId : null,
        IsOn(LookGroup.Time) ? DayTimeSeconds : null,
        IsOn(LookGroup.Weather) ? WeatherId : null,
        IsOn(LookGroup.Sun) ? Draft.Sun : null,
        IsOn(LookGroup.Stars) ? Draft.Stars : null,
        IsOn(LookGroup.Clouds) ? Draft.Clouds : null,
        IsOn(LookGroup.Rain) ? Draft.Rain : null,
        IsOn(LookGroup.Particles) ? Draft.Particles : null,
        IsOn(LookGroup.Wind) ? Draft.Wind : null,
        IsOn(LookGroup.Grade) ? Draft.Grade : null,
        IsOn(LookGroup.Effects) && !Effects.IsEmpty ? Effects : null);

    // What to write into the scene, when the desk no longer matches what it last wrote or followed.
    public EnvironmentOverride? ToWrite()
    {
        var composed = Composed();
        if (composed == written)
        {
            return null;
        }

        written = composed;
        return composed;
    }
}
