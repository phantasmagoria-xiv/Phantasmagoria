using System.Numerics;

namespace Phantasmagoria.Core.Stages;

// A yard's environment follows its plot's land. Where the land is not known it shows only while standing on the plot.
// An open-world stage's follows its anchor's footprint, fading in just inside the outline.
public sealed record YardAnchor(StageLocation Yard, PlotLand? Land, SiteAnchor? Site = null)
{
    public float WeightFor(StageLocation current, Vector3 position) =>
        Site is { } site ? (IsOnTheSameGround(current, site) ? site.WeightAt(position) : 0f)
        : !current.IsInSameWardAs(Yard) ? 0f
        : Land is { } land ? land.WeightAt(position)
        : current.Kind == StageKind.Yard && current.Plot == Yard.Plot ? 1f : 0f;

    private static bool IsOnTheSameGround(StageLocation current, SiteAnchor site) =>
        current.Kind is StageKind.OpenWorld or StageKind.Site && current.WorldId == site.WorldId && current.TerritoryType == site.TerritoryType;
}
