namespace Phantasmagoria.Core.Environment;

public sealed class EnvironmentDirector
{
    private readonly object gate = new();
    private EnvironmentOverride target = EnvironmentOverride.Nothing;
    private float weight;
    private EnvironmentSample lastReal;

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
}
