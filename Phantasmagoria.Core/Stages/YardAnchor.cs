using System.Numerics;

namespace Phantasmagoria.Core.Stages;

// A yard's environment follows its plot's land. Where the land is not known it shows only while standing on the plot.
public sealed record YardAnchor(StageLocation Yard, PlotLand? Land)
{
    public float WeightFor(StageLocation current, Vector3 position) =>
        !current.IsInSameWardAs(Yard) ? 0f
        : Land is { } land ? land.WeightAt(position)
        : current.Kind == StageKind.Yard && current.Plot == Yard.Plot ? 1f : 0f;
}
