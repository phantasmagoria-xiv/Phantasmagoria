using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The studio's second row: history, the handles, placing, lining things up, and on the right publishing and the stage's look.
// In the Perform workspace the tools for building give way to the controls that bring the whole stage back.
// The row only lays its tools out. Each is drawn by the piece both layouts use.
internal sealed class ToolRow(
    Workbench bench,
    HistoryTools history,
    HandleTools handles,
    PlaceTools place,
    ArrangeTools arrange,
    ShowControls show,
    SceneMenu scene)
{
    public void Draw()
    {
        var whyNot = bench.WhyNoEditing();
        var row = ChromeRoom.Row;
        history.Draw(whyNot);
        row.Divider();
        if (bench.Workspace == Workspace.Perform)
        {
            show.Draw(row);
        }
        else
        {
            handles.Draw(row);
            row.Divider();
            place.Draw(row, whyNot);
            row.Divider();
            arrange.Draw(row, whyNot);
            handles.DrawSnapping(row);
        }

        DrawRightHandSide();
    }

    private void DrawRightHandSide()
    {
        var roomyWidth = SceneMenu.Width(roomy: true);
        ImGui.SameLine();
        var room = ImGui.GetContentRegionAvail().X;
        var roomy = room >= roomyWidth;
        var width = roomy ? roomyWidth : SceneMenu.Width(roomy: false);
        if (room >= width)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - width);
        }
        else
        {
            ImGui.NewLine();
            roomy = ImGui.GetContentRegionAvail().X >= roomyWidth;
        }

        scene.Draw(roomy);
    }
}
