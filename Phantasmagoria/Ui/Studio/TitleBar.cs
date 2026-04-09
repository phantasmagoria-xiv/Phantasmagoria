using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The studio's top row: where you are and who is watching, the workspaces, the command box, and the ways out.
// The Playbill, Settings and Real world buttons are always there: when the row is short they lose their labels, never their place.
internal sealed class TitleBar(
    Workbench bench,
    TableauSharing sharing,
    SharingControls sharingControls,
    CommandBox commandBox,
    RealWorldSwitch realWorld,
    Action openSettings,
    Action openPlaybill)
{
    private const float LeastRoomForTheName = 90f;

    public void Draw()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var room = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorPosX();
        var name = Name();
        var panicLabel = realWorld.ScenesAreHeldBack ? "Allow scenes" : "Real world";

        var workspaces = Workspaces.All.Sum(arrangement => Kit.PillWidth(arrangement.Name)) + spacing * 0.5f * (Workspaces.All.Count - 1);
        var roomyButtons = CommandBox.FullWidth
            + Kit.IconTextButtonWidth(FontAwesomeIcon.TicketAlt, "Playbill")
            + Kit.IconTextButtonWidth(FontAwesomeIcon.Cog, "Settings")
            + Kit.IconTextButtonWidth(FontAwesomeIcon.PowerOff, panicLabel)
            + spacing * 3f;
        var tightButtons = Kit.IconButtonWidth * 4f + spacing * 3f;
        var icon = Kit.IconWidth(FontAwesomeIcon.TheaterMasks) + spacing;
        var roomyPill = Kit.PillWidth(sharingControls.PillText);

        var fixedWhenRoomy = icon + roomyPill + workspaces + roomyButtons + spacing * 4f;
        var roomy = room >= fixedWhenRoomy + Kit.Scaled(LeastRoomForTheName);
        var buttons = roomy ? roomyButtons : tightButtons;
        var briefPill = !roomy && room < icon + roomyPill + workspaces + buttons + spacing * 4f + Kit.Scaled(LeastRoomForTheName);
        var pill = briefPill ? Kit.PillWidth(sharingControls.ShortPillText) : roomyPill;
        var roomForTheName = MathF.Max(room - icon - pill - workspaces - buttons - spacing * 4f, 0f);

        ImGui.AlignTextToFramePadding();
        Kit.Icon(FontAwesomeIcon.TheaterMasks, Palette.Accent);
        var shown = Kit.Fitted(name, roomForTheName);
        if (shown.Length > 0)
        {
            ImGui.SameLine();
            ImGui.TextUnformatted(shown);
            Kit.Tip(shown == name ? null : name);
        }

        ImGui.SameLine();
        sharingControls.DrawPill(briefPill);

        var buttonsAt = start + room - buttons;
        ImGui.SameLine();
        var afterThePill = ImGui.GetCursorPosX();
        var centred = start + (room - workspaces) / 2f;
        ImGui.SetCursorPosX(Math.Clamp(centred, afterThePill, MathF.Max(afterThePill, buttonsAt - spacing - workspaces)));
        DrawWorkspaces(spacing * 0.5f);

        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(buttonsAt, ImGui.GetCursorPosX()));
        commandBox.Draw(withLabel: roomy);
        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.TicketAlt, "Playbill", "What the audience sees and agrees to."))
        {
            openPlaybill();
        }

        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Cog, "Settings", "Settings, your Lantern account and diagnostics."))
        {
            openSettings();
        }

        ImGui.SameLine();
        DrawRealWorld(roomy, panicLabel);
    }

    private string Name()
    {
        if (bench.Stage is not { } stage)
        {
            return "No stage here";
        }

        var where = StageTitle.Of(stage.Location);
        return sharing.Stage is { } shared ? $"{shared.VenueName} · {where}" : where;
    }

    private void DrawWorkspaces(float gap)
    {
        var current = bench.Workspace;
        foreach (var arrangement in Workspaces.All)
        {
            if (arrangement.Workspace != Workspace.Build)
            {
                ImGui.SameLine(0f, gap);
            }

            var isOn = arrangement.Workspace == current;
            var tip = $"{arrangement.Purpose} ({Shortcuts.LabelOf(Shortcuts.For(arrangement.Workspace))})";
            if (Kit.Pill(arrangement.Name, isOn ? Palette.Text : Palette.Muted, isOn ? Palette.Faded(Palette.Accent, 0.35f) : Palette.Lifted, tip))
            {
                bench.Show(arrangement.Workspace);
            }
        }
    }

    private void DrawRealWorld(bool withLabel, string label)
    {
        if (realWorld.ScenesAreHeldBack)
        {
            if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.Play, label, "Scenes are held back. Click to show them again. Also: /phantasm on", colour: Palette.Base, fill: Palette.Good))
            {
                realWorld.AllowScenesAgain();
            }
        }
        else if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.PowerOff, label, "Restore the real world: removes everything Phantasmagoria shows you, at once. Your scene is kept. Also: /phantasm off", colour: Palette.Base, fill: Palette.Bad))
        {
            realWorld.Restore();
        }
    }
}
