using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Interop.Assets;

namespace Phantasmagoria.Net;

// The markers over the Projection Anchors near the player, laid on the stage beside whatever it shows. They are the
// plugin's own, so no troupe's tableau or the player's grants decide them. The player's setting does. Without Penumbra
// the marker's guise could not be silenced, so no marker is shown at all.
internal sealed class AnchorMarkers(ProjectionAnchors anchors, ConsentGate consent, PenumbraLink penumbra)
{
    private (SiteAnchor Site, float Strength)[] marked = [];

    // The same scene for as long as the same anchors are marked at the same strength, so the stages have nothing to do meanwhile.
    public Scene Shown { get; private set; } = Scene.Empty;

    // Cheap to call every frame, on the framework thread, after the anchors have been followed.
    public void Follow()
    {
        (SiteAnchor Site, float Strength)[] now = anchors.Feet is { } feet && anchors.Standing.Count > 0 && consent.Book.ShowsAnchorMarkers && penumbra.IsAvailable
            ? [.. anchors.Standing
                .Where(site => AnchorMarker.IsShown(site, feet, markersAreOn: true, site.Id == anchors.BeingWorkedOn()))
                .Select(site => (site, AnchorMarker.StrengthAt(site, feet)))]
            : [];
        if (now.SequenceEqual(marked))
        {
            return;
        }

        marked = now;
        var markers = now.Select(mark => AnchorMarkerPrefab.For(mark.Site, mark.Strength)).ToArray();
        Shown = markers.Length == 0 ? Scene.Empty : Scene.Empty with
        {
            Furnishings = [.. markers.SelectMany(marker => marker.Furnishings)],
            Lights = [.. markers.SelectMany(marker => marker.Lights)],
            Effects = [.. markers.SelectMany(marker => marker.Effects)],
        };
    }
}
