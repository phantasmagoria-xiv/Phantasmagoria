using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// The Lantern account: linking this plugin, adding the character, groups, vouching for houses, and registering the house as a venue.
internal sealed class LanternPage(LanternLink link, TableauSharing sharing, LiveStateController liveState, SceneRealiser realiser, HouseVouching vouching) : ISettingsPage
{
    private const float LargestYardRadius = 30f;
    private const int NameLength = 32;

    private string serverAddress = link.Settings.ServerAddress;
    private string inviteCode = string.Empty;
    private string pluginName = string.Empty;
    private string characterNickname = string.Empty;
    private string venueName = string.Empty;
    private int troupeIndex;

    public string Title => "Lantern";

    public void Draw()
    {
        switch (link.State)
        {
            case LinkState.Unlinked:
                DrawUnlinked();
                break;
            case LinkState.AwaitingApproval:
                DrawAwaitingApproval();
                break;
            default:
                DrawLinked();
                break;
        }

        if (link.LastProblem is { } problem)
        {
            ImGui.Spacing();
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Bad);
        }
    }

    private void DrawUnlinked()
    {
        Kit.Heading("Link this plugin");
        ImGui.TextWrapped("Lantern is the service that carries a venue's scene to its guests. Linking opens the Phantasmagoria website in your browser: sign in there with Discord and approve the code shown here. No password is typed into the game.");
        ImGui.Spacing();
        using (var grid = new PropertyGrid("linking"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Lantern address", "Leave this alone unless your group runs its own Lantern.");
                if (ImGui.InputText("##address", ref serverAddress, 256))
                {
                    link.UseServer(serverAddress);
                }

                PropertyGrid.Row("Name this plugin", "How the Phantasmagoria website lists this installation, so you can tell your computers apart.");
                ImGui.InputTextWithHint("##plugin-name", "Home computer", ref pluginName, NameLength);
            }
        }

        if (Kit.IconTextButton(FontAwesomeIcon.Link, "Link this plugin", colour: Palette.Accent))
        {
            link.BeginLinking(pluginName);
        }
    }

    private void DrawAwaitingApproval()
    {
        Kit.Heading("Waiting for your approval");
        if (link.CodeToApprove is not { } code)
        {
            Kit.Muted("Asking Lantern for a code…");
        }
        else
        {
            ImGui.TextWrapped("The Phantasmagoria website has opened in your browser. Sign in there and approve this code:");
            ImGui.TextColored(Palette.Accent, code);
            if (Kit.Button("Open the website again", whyNot: link.ApprovalPage is null ? "Lantern has not given a page to open yet." : null))
            {
                link.OpenApprovalPage();
            }

            ImGui.SameLine();
        }

        if (ImGui.Button("Cancel linking"))
        {
            link.Unlink();
        }
    }

    private void DrawLinked()
    {
        Kit.Heading("Account");
        if (link.Me is not { } me)
        {
            Kit.Muted("Linked. Reaching Lantern…");
            DrawRefreshAndUnlink();
            return;
        }

        ImGui.TextUnformatted($"Linked as {me.Account.DisplayName} ({me.Account.Handle})");
        DrawRefreshAndUnlink();
        ImGui.Spacing();
        Kit.Heading("This character");
        if (!DrawCharacter())
        {
            return;
        }

        ImGui.Spacing();
        Kit.Heading("Groups");
        DrawTroupes(me);
        ImGui.Spacing();
        Kit.Heading("Here");
        DrawWhatIsHere();
        DrawSharedStage();
        DrawVenueRegistration(me);
        ImGui.Spacing();
        Kit.Heading("Your houses");
        vouching.DrawToggle();
        Kit.MutedWrapped(HouseVouching.Explanation);
        vouching.DrawResults();
    }

    private bool DrawCharacter()
    {
        switch (link.CharacterIsAdded)
        {
            case true:
                Kit.Notice(FontAwesomeIcon.CheckCircle, "This character is added to your account.", Palette.Good);
                return true;
            case false:
                ImGui.TextWrapped("This character is not added to your account. Phantasmagoria shares nothing and tells Lantern nothing while you play it.");
                ImGui.SetNextItemWidth(Kit.Scaled(200f));
                ImGui.InputTextWithHint("##nickname", "Nickname, e.g. Main", ref characterNickname, NameLength);
                ImGui.SameLine();
                if (ImGui.Button("Add this character"))
                {
                    link.AddThisCharacter(characterNickname);
                    characterNickname = string.Empty;
                }

                Kit.MutedWrapped("The nickname is how the Phantasmagoria website lists this character. Lantern is never told its real name.");
                return false;
            default:
                Kit.Muted(link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to use Lantern.");
                return false;
        }
    }

    private void DrawRefreshAndUnlink()
    {
        if (Kit.IconTextButton(FontAwesomeIcon.Sync, "Refresh", "Ask Lantern again for your account, groups and the venues here."))
        {
            link.Refresh();
        }

        ImGui.SameLine();
        if (Confirm.Button("Unlink", "This plugin will be unlinked from your Lantern account. Guests stop seeing what you host from here until you link again.", "Unlink"))
        {
            link.Unlink();
        }
    }

    private void DrawTroupes(Me me)
    {
        if (me.Troupes.Count == 0)
        {
            Kit.Muted("You are in no groups yet. Ask a group for an invite code, or found one on the Phantasmagoria website.");
        }
        else
        {
            using var table = ImRaii.Table("troupes", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
            if (table)
            {
                ImGui.TableSetupColumn("Group", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Your role", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(120f));
                ImGui.TableHeadersRow();
                foreach (var troupe in me.Troupes)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(troupe.Name);
                    ImGui.TableNextColumn();
                    ImGui.TextColored(troupe.MayRegisterVenues ? Palette.Accent : Palette.Muted, troupe.Role);
                }
            }
        }

        ImGui.SetNextItemWidth(Kit.Scaled(200f));
        ImGui.InputTextWithHint("##troupe-invite", "group invite code", ref inviteCode, 32);
        ImGui.SameLine();
        if (Kit.Button("Join group", whyNot: inviteCode.Trim().Length > 0 ? null : "Enter an invite code."))
        {
            link.RedeemTroupeInvite(inviteCode);
            inviteCode = string.Empty;
        }
    }

    private void DrawWhatIsHere()
    {
        if (link.Here.Count == 0)
        {
            Kit.Muted("No venue of your groups here.");
            return;
        }

        foreach (var sighting in link.Here)
        {
            var where = sighting.IsInsideTheHouse ? "You are inside" : $"In this ward, plot {sighting.House.Plot + 1}:";
            ImGui.TextWrapped($"{where} {sighting.Name}, a venue of {sighting.TroupeName}.");
        }
    }

    private void DrawSharedStage()
    {
        if (sharing.Stage is not { } stage)
        {
            return;
        }

        ImGui.TextWrapped(SharingPhrases.Standing(stage, sharing.Standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern));
        Kit.MutedWrapped(SharingPhrases.LiveLine(sharing.IsLive, stage.MayPublish, sharing.Audience));
        if (Kit.Button("Check again", "Ask Lantern whether a newer version has been published.", sharing.IsBusy ? "Asking Lantern…" : null))
        {
            sharing.CheckAgain();
        }

        if (stage.MayPublish)
        {
            ImGui.SameLine();
            Kit.Muted("Publishing is in the studio's toolbar.");
        }

        if (sharing.Notice is { } notice)
        {
            ImGui.TextWrapped(notice);
        }
    }

    private void DrawVenueRegistration(Me me)
    {
        var hosting = me.Troupes.Where(troupe => troupe.MayRegisterVenues).ToArray();
        var location = liveState.Location;
        if (hosting.Length == 0 || location.Kind is not (StageKind.Interior or StageKind.Yard))
        {
            return;
        }

        var house = new HouseAddress((int)location.WorldId, (int)location.TerritoryType, location.Ward, location.Plot);
        if (link.Here.Any(sighting => sighting.House == house))
        {
            return;
        }

        ImGui.Spacing();
        Kit.Heading("Register this house as a venue");
        Kit.MutedWrapped($"Ward {location.Ward + 1}, plot {location.Plot + 1}. Members of the group are then asked, when they visit, whether to see what you stage here.");
        troupeIndex = Math.Clamp(troupeIndex, 0, hosting.Length - 1);
        using (var grid = new PropertyGrid("venue"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Group");
                ImGui.Combo("##troupe", ref troupeIndex, hosting.Select(troupe => troupe.Name).ToArray(), hosting.Length);
                PropertyGrid.Row("Venue name");
                ImGui.InputTextWithHint("##venue-name", "venue name", ref venueName, 64);
            }
        }

        if (Kit.Button("Register venue", whyNot: venueName.Trim().Length > 0 ? null : "Give the venue a name."))
        {
            link.RegisterVenue(hosting[troupeIndex].TroupeId, venueName, house, YardOfTheOpenStage());
        }
    }

    private VenueYard? YardOfTheOpenStage() =>
        realiser.Stage is { Location.Kind: StageKind.Yard } && realiser.Editor.Current.Reach is { } reach
            ? new VenueYard(
                [reach.Centre.X, reach.Centre.Y, reach.Centre.Z],
                MathF.Min(reach.FullRadius + reach.FadeDistance, LargestYardRadius))
            : null;
}
