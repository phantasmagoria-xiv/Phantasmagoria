using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// A yard's environment is anchored to a spot and fades out with distance, so it does not cover the whole ward.
internal sealed class ReachEditor(Workbench bench, LiveStateController liveState)
{
    private float fullRadius = 12f;
    private float fadeDistance = 6f;

    public void Draw()
    {
        if (bench.Scene.Reach is { } saved)
        {
            (fullRadius, fadeDistance) = (saved.FullRadius, saved.FadeDistance);
        }

        using (var grid = new PropertyGrid("reach"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Full strength", "Within this distance of the anchor the environment shows at full strength.");
                ImGui.SliderFloat("##full", ref fullRadius, 2f, 40f, "%.1f");
                PropertyGrid.Row("Fade over", "Beyond that, it fades out over this distance.");
                ImGui.SliderFloat("##fade", ref fadeDistance, 0f, 20f, "%.1f");
            }
        }

        var onTheYard = liveState.Location.Kind == StageKind.Yard && bench.Stage is { Location.Kind: StageKind.Yard };
        var whyNot = onTheYard && bench.PlayerPosition is not null ? null : "Stand on the plot, in the yard, to anchor its environment.";
        if (Kit.Button("Anchor here", "Anchor the environment where you stand.", whyNot) && bench.PlayerPosition is { } here)
        {
            var volume = new ProximityVolume(here, fullRadius, fadeDistance);
            bench.Apply(scene => scene with { Reach = volume });
        }

        ImGui.SameLine();
        if (Kit.Button("Remove anchor", whyNot: bench.Scene.Reach is null ? "There is no anchor." : null))
        {
            bench.Apply(scene => scene with { Reach = null });
        }

        if (bench.Scene.Reach is { } reach && (reach.FullRadius != fullRadius || reach.FadeDistance != fadeDistance))
        {
            var resized = reach with { FullRadius = fullRadius, FadeDistance = fadeDistance };
            bench.Apply(scene => scene with { Reach = resized }, gesture: "reach");
        }

        DrawStatus();
    }

    private void DrawStatus()
    {
        if (liveState.YardAnchor is not { } anchor)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, "No anchor: on a yard, the environment applies across the whole ward.", Palette.Muted);
            return;
        }

        var distance = bench.PlayerPosition is { } position ? $", {anchor.Volume.HorizontalDistanceTo(position):0.0} from you" : string.Empty;
        Kit.MutedWrapped($"Anchored on plot {anchor.Yard.Plot + 1}, ward {anchor.Yard.Ward + 1}{distance}. Showing at {liveState.YardWeight:P0} where you are standing.");
    }
}
