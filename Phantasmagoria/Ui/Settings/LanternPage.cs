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

// The Lantern account: linking this device, adding the character, groups, vouching for houses, and registering the house as a venue.
internal sealed class LanternPage(LanternLink link, TableauSharing sharing, LiveStateController liveState, SceneRealiser realiser, HouseVouching vouching) : ISettingsPage
{
    private const float LargestYardRadius = 30f;
    private const int NameLength = 32;

    private string serverAddress = link.Settings.ServerAddress;
    private string inviteCode = string.Empty;
    private string deviceName = string.Empty;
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
        Kit.Heading("Link this device");
        ImGui.TextWrapped("Lantern sends a venue's scene to its guests. Linking opens the website: sign in with Discord and press Link. No password in the game.");
        Kit.MutedWrapped(link.IsPlayingACharacter
            ? "Your current character is added too."
            : "Log in to a character first. It's added as you link.");
        ImGui.Spacing();
        using (var grid = new PropertyGrid("linking"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Lantern address", "The Lantern server's address. Leave it unless your group runs its own server.");
                if (ImGui.InputText("##address", ref serverAddress, 256))
                {
                    link.UseServer(serverAddress);
                }

                PropertyGrid.Row("Name this device", "Tells your computers apart on the website.");
                ImGui.InputTextWithHint("##device-name", "Home computer", ref deviceName, NameLength);
                if (link.IsPlayingACharacter)
                {
                    PropertyGrid.Row("Nickname this character", "Lantern never learns its real name.");
                    ImGui.InputTextWithHint("##link-nickname", "Main", ref characterNickname, NameLength);
                }
            }
        }

        if (Kit.IconTextButton(FontAwesomeIcon.Link, "Link this device", colour: Palette.Accent))
        {
            link.BeginLinking(deviceName, characterNickname);
            characterNickname = string.Empty;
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
            ImGui.TextWrapped(link.LinkedWithACharacter
                ? "On the website, sign in, check it shows this code and press Link. Your current character comes too."
                : "On the website, sign in, check it shows this code and press Link.");
            ImGui.TextColored(Palette.Accent, code);
            if (link.WaitsForTheLodestone)
            {
                ImGui.TextWrapped(LinkClaim.WhyTheLodestone);
            }

            if (Kit.Button("Open the website again", whyNot: link.ApprovalPage is null ? "No page from Lantern yet." : null))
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
            Kit.Muted("Linked. Connecting to Lantern…");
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
                Kit.Notice(FontAwesomeIcon.CheckCircle, "Added to your account.", Palette.Good);
                return true;
            case false:
                ImGui.TextWrapped("Not added to your account. Nothing is shared or sent to Lantern while you play it.");
                ImGui.SetNextItemWidth(Kit.Scaled(200f));
                ImGui.InputTextWithHint("##nickname", "Nickname, e.g. Main", ref characterNickname, NameLength);
                ImGui.SameLine();
                if (ImGui.Button("Add this character"))
                {
                    link.AddThisCharacter(characterNickname);
                    characterNickname = string.Empty;
                }

                Kit.MutedWrapped("Lantern never learns its real name.");
                return false;
            default:
                Kit.Muted(link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to use Lantern.");
                return false;
        }
    }

    private void DrawRefreshAndUnlink()
    {
        if (Kit.IconTextButton(FontAwesomeIcon.Sync, "Refresh", "Reloads account, groups and venues from Lantern."))
        {
            link.Refresh();
        }

        ImGui.SameLine();
        if (Confirm.Button("Unlink", "Unlink this device? Guests stop seeing what you host from here.", "Unlink"))
        {
            link.Unlink();
        }
    }

    private void DrawTroupes(Me me)
    {
        if (me.Troupes.Count == 0)
        {
            Kit.Muted("No groups yet. Join with an invite code, or make one on the website.");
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
                    ImGui.TextColored(troupe.MayRegisterVenues ? Palette.Accent : Palette.Muted, SharingPhrases.RoleName(troupe.Role));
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
            var where = sighting.IsInsideTheHouse ? "You're inside" : $"In this ward, plot {sighting.House.Plot + 1}:";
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
        if (Kit.Button("Check again", "Looks for a newer published version.", sharing.IsBusy ? "Asking Lantern…" : null))
        {
            sharing.CheckAgain();
        }

        if (stage.MayPublish)
        {
            ImGui.SameLine();
            Kit.Muted("Publish from the Studio toolbar.");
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
        Kit.MutedWrapped($"Ward {location.Ward + 1}, plot {location.Plot + 1}. Once it's registered, group members who visit are asked if they want to see your changes.");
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
        realiser.Land is { } land ? new VenueYard([land.Middle.X, 0f, land.Middle.Y], MathF.Min(land.Radius, LargestYardRadius)) : null;
}
