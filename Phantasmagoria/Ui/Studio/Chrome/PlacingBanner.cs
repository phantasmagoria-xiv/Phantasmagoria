using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What is armed and how to stop, as a pill over the world: placing never moves what is under the pointer, and the
// banner is there whichever layout the Studio wears and whether or not its window is folded away.
internal sealed class PlacingBanner(Workbench bench)
{
    private const ImGuiWindowFlags Chrome = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking;

    private readonly StudioTheme theme = new();

    public void Draw()
    {
        var placement = bench.Placement;
        if (!placement.IsArmed)
        {
            placement.Banner = null;
            return;
        }

        theme.PutOn();
        try
        {
            DrawPill(placement);
        }
        finally
        {
            theme.TakeOff();
        }
    }

    private void DrawPill(PlacementTool placement)
    {
        var screen = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(screen.WorkPos + new Vector2(screen.WorkSize.X / 2f, Kit.Scaled(56f)), ImGuiCond.Always, new Vector2(0.5f, 0f));
        using var fill = ImRaii.PushColor(ImGuiCol.WindowBg, Palette.Faded(Palette.Base, 0.92f));
        using var edge = ImRaii.PushColor(ImGuiCol.Border, Palette.Accent);
        using var round = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, Kit.Scaled(8f));
        using var line = ImRaii.PushStyle(ImGuiStyleVar.WindowBorderSize, 1f);
        if (ImGui.Begin("##phantasmagoria-placing-banner", Chrome))
        {
            ImGui.AlignTextToFramePadding();
            Kit.Icon(FontAwesomeIcon.HandPointer, Palette.Accent);
            ImGui.SameLine();
            ImGui.TextUnformatted($"Placing {placement.Label}: click to place");
            ImGui.SameLine();
            Kit.Muted(PlacementTool.HowToStop);
            ImGui.SameLine();
            if (Kit.Button("Stop", PlacementTool.HowToStop))
            {
                bench.StopPlacing();
            }

            placement.Banner = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        }

        ImGui.End();
    }
}
