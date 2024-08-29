using System.Numerics;

namespace Phantasmagoria.Core.Stages;

public sealed record YardAnchor(StageLocation Yard, ProximityVolume Volume)
{
    public float WeightFor(StageLocation current, Vector3 position) =>
        current.IsInSameWardAs(Yard) ? Volume.WeightAt(position) : 0f;
}
