using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class YardSection(LiveStateController liveState, SceneRealiser realiser, IObjectTable objects) : IProofSection
{
    private float fullRadius = 12f;
    private float fadeDistance = 6f;

    public string Title => "Location and yard";

    public void Draw()
    {
        DrawLocation(liveState.Location);
        ImGui.Separator();
        DrawAnchorControls();
        DrawAnchorStatus();
    }

    private static void DrawLocation(StageLocation location)
    {
        ImGui.Text($"Here: {location.Kind}");
        ImGui.Text($"World {location.WorldId}, territory {location.TerritoryType}");
        ImGui.Text($"Ward {Numbered(location.Ward)}, plot {Numbered(location.Plot)}, room {Numbered(location.Room)}, division {location.Division}");
    }

    private static string Numbered(int zeroBased) => zeroBased < 0 ? "—" : $"{zeroBased + 1} (raw {zeroBased})";

    private void DrawAnchorControls()
    {
        var editor = realiser.Editor;
        if (editor.Current.Reach is { } saved)
        {
            (fullRadius, fadeDistance) = (saved.FullRadius, saved.FadeDistance);
        }

        ImGui.SliderFloat("Full-strength radius", ref fullRadius, 2f, 40f);
        ImGui.SliderFloat("Fade distance", ref fadeDistance, 0f, 20f);

        var standingOnTheStagesPlot =
            liveState.Location.Kind == StageKind.Yard
            && realiser.Stage is { Location.Kind: StageKind.Yard }
            && objects.LocalPlayer is not null;
        using (new DisabledUnless(standingOnTheStagesPlot))
        {
            if (ImGui.Button("Anchor the environment here") && objects.LocalPlayer is { } player)
            {
                var here = new ProximityVolume(player.Position, fullRadius, fadeDistance);
                editor.Apply(scene => scene with { Reach = here });
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove anchor"))
        {
            editor.Apply(scene => scene with { Reach = null });
        }

        if (editor.Current.Reach is { } reach && (reach.FullRadius != fullRadius || reach.FadeDistance != fadeDistance))
        {
            var resized = reach with { FullRadius = fullRadius, FadeDistance = fadeDistance };
            editor.Apply(scene => scene with { Reach = resized }, gesture: "reach");
        }
    }

    private void DrawAnchorStatus()
    {
        if (liveState.YardAnchor is not { } anchor)
        {
            ImGui.Text("No anchor: on a yard, the environment applies across the whole ward.");
            return;
        }

        ImGui.Text($"Anchored to ward {Numbered(anchor.Yard.Ward)}, plot {Numbered(anchor.Yard.Plot)}");
        if (objects.LocalPlayer is { } player)
        {
            ImGui.Text($"Distance from anchor {anchor.Volume.HorizontalDistanceTo(player.Position):0.0}");
        }

        ImGui.Text($"Yard weight {liveState.YardWeight:P0}, applied weight {liveState.Weight * liveState.YardWeight:P0}");
    }
}
