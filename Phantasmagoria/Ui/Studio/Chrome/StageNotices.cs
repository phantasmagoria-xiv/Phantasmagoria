using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What stands where the panels would when there is no stage to work on: not in a house, or a venue's stage closed to the player.
// In the open world, where a Projection Anchor can be set down, the way to set one down stands there instead.
internal sealed class StageNotices(Workbench bench, Action openSettings, Action openPlaybill, AnchorEditor anchors)
{
    private const string NotInAHouse = "Scenes are built inside a house or its yard. Go in and the Studio opens it.";

    // True when a notice was drawn in place of the stage. In the window it is set in the middle of the room it has;
    // in a piece of World-first it is as small as its words.
    public bool Draw(bool inAPiece = false)
    {
        if (bench.Stage is null && anchors.Applies)
        {
            Kit.Icon(FontAwesomeIcon.MapMarkerAlt, Palette.Accent);
            ImGui.SameLine();
            ImGui.TextUnformatted("Not on a Projection Anchor");
            anchors.DrawSetDown();
            return true;
        }

        if (bench.Stage is null && bench.IsOnTheStreet)
        {
            DrawOnTheStreet(inAPiece);
            return true;
        }

        if (bench.Stage is null)
        {
            if (inAPiece)
            {
                Kit.Icon(FontAwesomeIcon.DoorOpen, Palette.Accent);
                ImGui.SameLine();
                ImGui.TextUnformatted("Not in a house");
                Kit.MutedWrapped(NotInAHouse);
            }
            else
            {
                Kit.EmptyState(FontAwesomeIcon.DoorOpen, "Not in a house", NotInAHouse);
            }

            return true;
        }

        if (bench.ClosedStage is not { } closed)
        {
            return false;
        }

        if (inAPiece)
        {
            ImGui.TextWrapped(StudioAccess.ClosedNotice(closed));
            DrawWaysOnward();
        }
        else
        {
            DrawClosed(closed);
        }

        return true;
    }

    // Out on a ward's street there is nothing to build on, except the yard let go of here, which can be taken up again.
    private void DrawOnTheStreet(bool inAPiece)
    {
        if (inAPiece)
        {
            Kit.Icon(FontAwesomeIcon.Road, Palette.Accent);
            ImGui.SameLine();
            ImGui.TextUnformatted("On the street");
            Kit.MutedWrapped(Workbench.StreetNotice);
        }
        else
        {
            Kit.EmptyState(FontAwesomeIcon.Road, "On the street", Workbench.StreetNotice);
        }

        if (bench.YardLetGo is { } yard && Kit.IconTextButton(FontAwesomeIcon.Home, $"Work on {StageTitle.Of(yard.Location)} again", "Take the yard up again from here. It stays your stage anywhere in its ward."))
        {
            bench.TakeUpTheYard();
        }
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
