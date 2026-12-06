using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Where you are and who is watching: the stage being worked on and the place, the sharing pill, and the way to every
// stage of the player's. From a yard's street it lets go of the yard or takes it up again too.
internal sealed class WhereBadge(Workbench bench, TableauSharing sharing, SharingControls sharingControls)
{
    private const string StageMenu = "stage";

    public static float IconWidth => Kit.IconWidth(FontAwesomeIcon.TheaterMasks) + ImGui.GetStyle().ItemSpacing.X;

    public string Name
    {
        get
        {
            if (bench.Stage is not { } stage)
            {
                return bench.IsOnTheStreet ? "On the street"
                    : bench.IsInTheOpenWorld ? "Not on a Projection Anchor"
                    : "Not in a house";
            }

            var where = StageTitle.Of(stage.Location);
            var named = sharing.Stage is { } shared ? $"{shared.VenueName} · {where}" : where;
            return bench.HoldsTheYardFromTheStreet ? $"{named}, from the street" : named;
        }
    }

    // The switch beside the name, and the gap before it.
    public float SwitchWidth => Kit.IconButtonWidth + ImGui.GetStyle().ItemSpacing.X;

    private bool Offers => bench.HoldsTheYardFromTheStreet || bench.YardLetGo is not null;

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

        DrawSwitch();
        ImGui.SameLine();
        sharingControls.DrawPill(briefPill);
    }

    // With no choice to make here, the switch opens the Stages panel. On a yard's street it opens a menu of the choices.
    private void DrawSwitch()
    {
        ImGui.SameLine();
        if (!Offers)
        {
            if (Kit.IconButton(FontAwesomeIcon.MapMarkedAlt, "All your stages", bare: true))
            {
                bench.ShowPanel(Workspaces.Stages);
            }

            return;
        }

        var holding = bench.HoldsTheYardFromTheStreet;
        if (Kit.IconButton(FontAwesomeIcon.ExchangeAlt, "Which stage you're working on", bare: true))
        {
            ImGui.OpenPopup(StageMenu);
        }

        using var menu = ImRaii.Popup(StageMenu);
        if (!menu)
        {
            return;
        }

        Kit.Heading("Working on");
        if (holding && bench.Stage is { } stage)
        {
            ImGui.TextUnformatted(StageTitle.Of(stage.Location));
            Kit.MutedWrapped("Your stage anywhere in its ward.");
            if (ImGui.MenuItem("Let go of the yard"))
            {
                bench.LetGoOfTheYard();
            }

            Kit.Tip("Stepping back onto the plot takes it up again.");
            if (ImGui.MenuItem("Set down a Projection Anchor here"))
            {
                bench.LetGoOfTheYard();
            }

            Kit.Tip("Lets go of the yard first.");
        }
        else if (bench.YardLetGo is { } yard)
        {
            Kit.Muted("Nothing: you're on the street.");
            if (ImGui.MenuItem($"Work on {StageTitle.Of(yard.Location)} again"))
            {
                bench.TakeUpTheYard();
            }
        }

        ImGui.Separator();
        if (ImGui.MenuItem("All your stages"))
        {
            bench.ShowPanel(Workspaces.Stages);
        }
    }
}
