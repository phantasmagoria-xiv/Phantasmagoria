using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Where you are and who is watching: the venue and the place, and the sharing pill.
internal sealed class WhereBadge(Workbench bench, TableauSharing sharing, SharingControls sharingControls)
{
    public static float IconWidth => Kit.IconWidth(FontAwesomeIcon.TheaterMasks) + ImGui.GetStyle().ItemSpacing.X;

    public string Name
    {
        get
        {
            if (bench.Stage is not { } stage)
            {
                return "Not in a house";
            }

            var where = StageTitle.Of(stage.Location);
            return sharing.Stage is { } shared ? $"{shared.VenueName} · {where}" : where;
        }
    }

    public float PillWidth(bool brief) => Kit.PillWidth(brief ? sharingControls.ShortPillText : sharingControls.PillText);

    // The name is cut short to the room it is given, and left out when there is none.
    public void Draw(float roomForTheName, bool briefPill)
    {
        var name = Name;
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
    }
}
