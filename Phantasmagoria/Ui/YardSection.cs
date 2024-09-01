using ImGuiNET;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class YardSection(LiveStateController liveState, IClientState clientState) : IProofSection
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
        ImGui.SliderFloat("Full-strength radius", ref fullRadius, 2f, 40f);
        ImGui.SliderFloat("Fade distance", ref fadeDistance, 0f, 20f);

        var standingOnAPlot = liveState.Location.Kind == StageKind.Yard && clientState.LocalPlayer is not null;
        using (new DisabledUnless(standingOnAPlot))
        {
            if (ImGui.Button("Anchor the environment to this plot") && clientState.LocalPlayer is { } player)
            {
                liveState.YardAnchor = new YardAnchor(liveState.Location, new ProximityVolume(player.Position, fullRadius, fadeDistance));
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove anchor"))
        {
            liveState.YardAnchor = null;
        }

        if (liveState.YardAnchor is { } anchor)
        {
            liveState.YardAnchor = anchor with { Volume = anchor.Volume with { FullRadius = fullRadius, FadeDistance = fadeDistance } };
        }
    }

    private void DrawAnchorStatus()
    {
        if (liveState.YardAnchor is not { } anchor)
        {
            ImGui.Text("No anchor: environment overrides apply everywhere.");
            return;
        }

        ImGui.Text($"Anchored to ward {Numbered(anchor.Yard.Ward)}, plot {Numbered(anchor.Yard.Plot)}");
        if (clientState.LocalPlayer is { } player)
        {
            ImGui.Text($"Distance from anchor {anchor.Volume.HorizontalDistanceTo(player.Position):0.0}");
        }

        ImGui.Text($"Yard weight {liveState.YardWeight:P0}, applied weight {liveState.Weight * liveState.YardWeight:P0}");
    }
}
