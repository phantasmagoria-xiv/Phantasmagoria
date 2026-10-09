using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What stands where the panels would when there is no stage to work on: not in a house, or a venue's stage closed to the player.
internal sealed class StageNotices(Workbench bench, Action openSettings, Action openPlaybill)
{
    // True when a notice was drawn in place of the stage.
    public bool Draw()
    {
        if (bench.Stage is null)
        {
            Kit.EmptyState(
                FontAwesomeIcon.DoorOpen,
                "Not in a house",
                "You can only build scenes inside a house or in its yard. Go into a house or onto its plot and the Studio opens that scene.");
            return true;
        }

        if (bench.ClosedStage is { } closed)
        {
            DrawClosed(closed);
            return true;
        }

        return false;
    }

    public static void DrawEveryPanelIsFloating() =>
        Kit.EmptyState(FontAwesomeIcon.WindowRestore, "Every panel is floating", "Close a panel's window, or use its title-bar button, to dock it here.");

    // A guest is shown nothing of how a venue is staged: one notice, and the two windows that are theirs.
    private void DrawClosed(SharedStage closed)
    {
        var notice = StudioAccess.ClosedNotice(closed);
        var available = ImGui.GetContentRegionAvail();
        var buttons = Kit.IconTextButtonWidth(FontAwesomeIcon.TicketAlt, "Open the Playbill") + ImGui.GetStyle().ItemSpacing.X + Kit.IconTextButtonWidth(FontAwesomeIcon.Cog, "Open Settings");
        var noticeWidth = MathF.Min(ImGui.CalcTextSize(notice).X, available.X);
        ImGui.SetCursorPos(new Vector2(MathF.Max((available.X - noticeWidth) / 2f, 0f), MathF.Max(available.Y * 0.4f - ImGui.GetFrameHeight(), 0f)));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + noticeWidth);
        ImGui.TextUnformatted(notice);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        ImGui.SetCursorPosX(MathF.Max((available.X - buttons) / 2f, 0f));
        DrawWaysOnward();
    }

    private void DrawWaysOnward()
    {
        if (Kit.IconTextButton(FontAwesomeIcon.TicketAlt, "Open the Playbill", "What this venue shows you."))
        {
            openPlaybill();
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.Cog, "Open Settings", null))
        {
            openSettings();
        }
    }
}
