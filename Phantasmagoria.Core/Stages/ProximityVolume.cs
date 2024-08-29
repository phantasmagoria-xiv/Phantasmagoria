using System.Numerics;

namespace Phantasmagoria.Core.Stages;

public readonly record struct ProximityVolume(Vector3 Centre, float FullRadius, float FadeDistance)
{
    public float HorizontalDistanceTo(Vector3 position) =>
        Vector2.Distance(new Vector2(Centre.X, Centre.Z), new Vector2(position.X, position.Z));

    public float WeightAt(Vector3 position)
    {
        var beyondFullRadius = HorizontalDistanceTo(position) - FullRadius;
        if (beyondFullRadius <= 0f)
        {
            return 1f;
        }

        if (FadeDistance <= 0f || beyondFullRadius >= FadeDistance)
        {
            return 0f;
        }

        var remaining = 1f - beyondFullRadius / FadeDistance;
        return remaining * remaining * (3f - 2f * remaining);
    }
}
