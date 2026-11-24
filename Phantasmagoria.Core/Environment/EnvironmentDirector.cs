using System.Numerics;

namespace Phantasmagoria.Core.Environment;

// Stages the environment for this player at full strength, layer over layer: the game's own, the scene's,
// the zones by where the player stands, then what is being performed. The master weight then blends from
// the game's own toward that, so hiding everything or walking off a yard fades every layer together.
public sealed class EnvironmentDirector
{
    private const LookParts PartsOfTheLook = ~(LookParts.Time | LookParts.Weather | LookParts.WeatherEffects);

    private readonly Lock gate = new();
    private EnvironmentOverride target = EnvironmentOverride.Nothing;
    private LookParts targetParts;
    private ZoneLayers zones = ZoneLayers.None;
    private IPerformedLook? performed;
    private long performedAtMs;
    private float weight;
    private EnvironmentSample lastReal;
    private float lastRealDayTime;
    private bool directsTheHour;

    public EnvironmentOverride Target
    {
        get { lock (gate) return target; }
        set { lock (gate) (target, targetParts) = (value, StagedLook.PartsOf(value)); }
    }

    public ZoneLayers Zones
    {
        get { lock (gate) return zones; }
        set { lock (gate) zones = value; }
    }

    public float Weight
    {
        get { lock (gate) return weight; }
        set { lock (gate) weight = value; }
    }

    public EnvironmentSample LastReal
    {
        get { lock (gate) return lastReal; }
    }

    public float LastRealDayTimeSeconds
    {
        get { lock (gate) return lastRealDayTime; }
    }

    // Whether the hour last directed was anything but the game's own.
    public bool DirectsTheHour
    {
        get { lock (gate) return directsTheHour; }
    }

    // Where the player stands among the zones. Nowhere when there is no player to place.
    public void StandAt(Vector3? position)
    {
        lock (gate)
        {
            if (position is { } here)
            {
                zones.StandAt(here);
            }
            else
            {
                zones.StandNowhere();
            }
        }
    }

    public void Perform(IPerformedLook? look, long atMs)
    {
        lock (gate)
        {
            (performed, performedAtMs) = (look, atMs);
        }
    }

    public EnvironmentSample Direct(EnvironmentSample real)
    {
        lock (gate)
        {
            lastReal = real;
            if (weight <= 0f)
            {
                return real;
            }

            var staged = Staged(new StagedLook(real, LookParts.None, 0f, 0));
            if (staged.Spoken == LookParts.None && target.IsEmpty && performed is null)
            {
                return real;
            }

            return VisibilityFloor.Enforce(
                EnvironmentBlend.Between(real, staged.Look, staged.Spoken & PartsOfTheLook, weight),
                staged.Speaks(LookParts.Grade));
        }
    }

    public float DirectDayTime(float realSeconds)
    {
        lock (gate)
        {
            lastRealDayTime = realSeconds;
            var staged = weight > 0f ? Staged(new StagedLook(default, LookParts.None, realSeconds, 0)) : default;
            directsTheHour = staged.Speaks(LookParts.Time);
            return directsTheHour ? TimeOfDay.Blend(realSeconds, staged.DayTimeSeconds, weight) : realSeconds;
        }
    }

    public byte DirectWeather(byte realWeather)
    {
        lock (gate)
        {
            if (weight <= 0f)
            {
                return realWeather;
            }

            var staged = Staged(new StagedLook(default, LookParts.None, 0f, realWeather));
            return staged.Speaks(LookParts.Weather) ? EnvironmentBlend.Switch(realWeather, (byte?)staged.Weather, weight) : realWeather;
        }
    }

    // The weather effects to hand the game's weather renderer, or none to leave it the zone's own. Nothing about them
    // can be mixed, so they are taken at halfway and the renderer's own fade between files carries the change.
    public WeatherEffectsLook? DirectWeatherEffects()
    {
        lock (gate)
        {
            if (weight <= 0f)
            {
                return null;
            }

            var staged = Staged(new StagedLook(default, LookParts.None, 0f, 0));
            return EnvironmentBlend.Take(staged.WeatherEffects, weight);
        }
    }

    private StagedLook Staged(StagedLook real)
    {
        var staged = zones.Over(real.Wearing(target, targetParts, 1f, switched: true));
        return performed is null ? staged : performed.Over(staged, performedAtMs);
    }
}
