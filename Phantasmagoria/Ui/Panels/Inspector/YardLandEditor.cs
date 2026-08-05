using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// A yard keeps to its own plot: its dressing and environment show on the land and just past its edge, and fade out
// as one walks away, so no yard can cover the ward. Anything placed off the land is hidden and left out when published.
internal sealed class YardLandEditor(Workbench bench, LiveStateController liveState)
{
    private bool hadStrays;

    // Indoors a scene can go anywhere, so there is nothing to show.
    public bool Applies => bench.Stage is { Location.Kind: StageKind.Yard };

    // True once when something first stands off the plot, so its section opens to say so.
    public bool HasJustStrayed()
    {
        var strays = bench.Land is { } land && land.OffTheLand(bench.Scene).Any();
        var opened = strays && !hadStrays;
        hadStrays = strays;
        return opened;
    }

    public void Draw()
    {
        if (bench.Stage is not { Location.Kind: StageKind.Yard } yard)
        {
            return;
        }

        if (bench.Land is not { } land)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, "The service doesn't know this plot's land, so the yard shows only while standing on it.", Palette.Muted);
            return;
        }

        Kit.MutedWrapped(
            $"Plot {yard.Location.Plot + 1}'s land, {land.Half.X * 2f:0} by {land.Half.Y * 2f:0} yalms. "
            + $"Full up to {PlotLand.Margin:0} yalms past the edge, fading over {PlotLand.FadeDistance:0} more.");
        if (bench.PlayerPosition is { } feet)
        {
            var beyond = land.BeyondTheEdge(feet);
            Kit.Muted(beyond <= 0f ? $"On the land: showing at {liveState.YardWeight:P0}." : $"{beyond:0.0} yalms off the land: showing at {liveState.YardWeight:P0}.");
        }

        var off = land.OffTheLand(bench.Scene).ToList();
        if (off.Count == 0)
        {
            return;
        }

        var them = off.Count == 1 ? "it" : "them";
        Kit.Notice(FontAwesomeIcon.ExclamationTriangle, $"{Counted.Of(off.Count, "thing")} off the plot: unseen, and left out when published.", Palette.Caution);
        if (Kit.Button($"Select {them}", "To move back on."))
        {
            bench.Selection.Select(off);
        }

        ImGui.SameLine();
        if (Kit.Button($"Remove {them}", "From the scene."))
        {
            bench.Apply(scene => off.Aggregate(scene, (kept, id) => kept.Without(id)));
        }
    }
}
