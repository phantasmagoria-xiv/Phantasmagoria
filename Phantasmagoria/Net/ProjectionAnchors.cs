using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Interop.Housing;

namespace Phantasmagoria.Net;

// Everything about the open-world stages around the player: which Lantern knows of, which one they stand on, where the
// game puts them, and the places in this territory they keep clear of.
internal sealed class ProjectionAnchors(LanternLink link, StageLocator locator, ExclusionReader exclusions, IObjectTable objects)
{
    public AnchorLink Lantern { get; } = new(link);

    public SiteTracker Tracker { get; } = new();

    public SiteAnchor? Here => Tracker.Active;

    private StageLocation here;

    // On a housing street, the ward.
    public int Instance => here.InstanceWith(locator.Instance);

    public uint? IntendedUse => locator.IntendedUse;

    public Vector3? Feet => objects.LocalPlayer?.Position;

    // Every anchor known in the area the player is in, near or not.
    public IReadOnlyList<SiteAnchor> Standing { get; private set; } = [];

    // The anchor the Studio is moving or resizing, whose marker steps aside meanwhile.
    public Func<Guid?> BeingWorkedOn { get; set; } = () => null;

    // Cheap to call every frame, on the framework thread.
    public void Follow(StageLocation location)
    {
        here = location;
        var feet = Feet;
        Lantern.Follow(location, Instance, feet);
        if (location.TakesAnchors)
        {
            Tracker.Follow(Lantern.Known, location, Instance, feet);
            Standing = [.. Lantern.Known.Where(site => site.StandsIn(location, Instance))];
        }
        else
        {
            Tracker.Forget();
            Standing = [];
        }
    }

    // Nothing until this territory's places have been read.
    public ExclusionZones? KeptClearIn(uint territoryType) => exclusions.For(territoryType);

    public ExclusionZones KeptClearHere => Here is { } site ? exclusions.For(site.TerritoryType) ?? ExclusionZones.None : ExclusionZones.None;
}
