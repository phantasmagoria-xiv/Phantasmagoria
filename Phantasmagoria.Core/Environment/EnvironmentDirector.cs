namespace Phantasmagoria.Core.Environment;

public sealed class EnvironmentDirector
{
    private readonly object gate = new();
    private EnvironmentOverride target = EnvironmentOverride.Nothing;
    private float weight;
    private EnvironmentSample lastReal;
    private float lastRealDayTime;

    public EnvironmentOverride Target
    {
        get { lock (gate) return target; }
        set { lock (gate) target = value; }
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

    public EnvironmentSample Direct(EnvironmentSample real)
    {
        lock (gate)
        {
            lastReal = real;
            if (weight <= 0f || target.IsEmpty)
            {
                return real;
            }

            return VisibilityFloor.Enforce(EnvironmentBlend.Toward(real, target, weight));
        }
    }

    public float DirectDayTime(float realSeconds)
    {
        lock (gate)
        {
            lastRealDayTime = realSeconds;
            return target.DayTimeSeconds is { } chosen && weight > 0f
                ? TimeOfDay.Blend(realSeconds, chosen, weight)
                : realSeconds;
        }
    }

    public byte DirectWeather(byte realWeather)
    {
        lock (gate)
        {
            return EnvironmentBlend.Switch(realWeather, target.WeatherId, weight);
        }
    }
}
