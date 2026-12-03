using Dalamud.Bindings.ImGui;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The studio's top row: where you are and who is watching, the workspaces, the command box, and the ways out.
// The Playbill, Settings and Real world buttons are always there: when the row is short they lose their labels, never their place.
// The row only shares out its width. What stands in it is drawn by the pieces both layouts use.
internal sealed class TitleBar(WhereBadge where, WorkspaceSwitch workspaceSwitch, WaysOut waysOut)
{
    private const float LeastRoomForTheName = 90f;

    public void Draw()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var room = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorPosX();

        var workspaces = WorkspaceSwitch.Width;
        var roomyButtons = waysOut.Width(roomy: true);
        var tightButtons = waysOut.Width(roomy: false);
        var icon = WhereBadge.IconWidth + where.SwitchWidth;
        var roomyPill = where.PillWidth(brief: false);

        var fixedWhenRoomy = icon + roomyPill + workspaces + roomyButtons + spacing * 4f;
        var roomy = room >= fixedWhenRoomy + Kit.Scaled(LeastRoomForTheName);
        var buttons = roomy ? roomyButtons : tightButtons;
        var briefPill = !roomy && room < icon + roomyPill + workspaces + buttons + spacing * 4f + Kit.Scaled(LeastRoomForTheName);
        var pill = briefPill ? where.PillWidth(brief: true) : roomyPill;
        var roomForTheName = MathF.Max(room - icon - pill - workspaces - buttons - spacing * 4f, 0f);

        where.Draw(roomForTheName, briefPill);

        var buttonsAt = start + room - buttons;
        ImGui.SameLine();
        var afterThePill = ImGui.GetCursorPosX();
        var centred = start + (room - workspaces) / 2f;
        ImGui.SetCursorPosX(Math.Clamp(centred, afterThePill, MathF.Max(afterThePill, buttonsAt - spacing - workspaces)));
        workspaceSwitch.Draw();

        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(buttonsAt, ImGui.GetCursorPosX()));
        waysOut.Draw(new ChromeRoom(roomy));
    }
}
