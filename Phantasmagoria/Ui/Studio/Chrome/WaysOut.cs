using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// The command box, the Playbill, Settings and Hide all. They are always there: short of room they lose their words, never their place.
internal sealed class WaysOut(CommandBox commandBox, RealWorldSwitch realWorld, Action openSettings, Action openPlaybill)
{
    private string PanicLabel => realWorld.ScenesAreHeldBack ? "Allow scenes" : "Hide all";

    public float Width(bool roomy)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        return roomy
            ? CommandBox.FullWidth
                + Kit.IconTextButtonWidth(FontAwesomeIcon.TicketAlt, "Playbill")
                + Kit.IconTextButtonWidth(FontAwesomeIcon.Cog, "Settings")
                + Kit.IconTextButtonWidth(FontAwesomeIcon.PowerOff, PanicLabel)
                + spacing * 3f
            : Kit.IconButtonWidth * 4f + spacing * 3f;
    }

    public void Draw(ChromeRoom room)
    {
        commandBox.Draw(withLabel: room.Roomy, withinTheScreen: room.InAPiece);
        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.TicketAlt, "Playbill", "What's changed here, and what stages may show you."))
        {
            openPlaybill();
        }

        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.Cog, "Settings", "Safety, Lantern account and diagnostics."))
        {
            openSettings();
        }

        ImGui.SameLine();
        DrawRealWorld(room.Roomy);
    }

    public void DrawRealWorld(bool withLabel)
    {
        var label = PanicLabel;
        if (realWorld.ScenesAreHeldBack)
        {
            if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.Play, label, "Scenes are off. Also: /phantasm on", colour: Palette.Base, fill: Palette.Good))
            {
                realWorld.AllowScenesAgain();
            }
        }
        else if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.PowerOff, label, "Hide everything at once. Your scene is kept. Also: /phantasm off", colour: Palette.Base, fill: Palette.Bad))
        {
            realWorld.Restore();
        }
    }
}
