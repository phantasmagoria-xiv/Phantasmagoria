using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Housing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// The Lantern account: linking this device, adding the character, groups and what each may show, vouching for houses, and
// registering the house as a venue.
internal sealed class LanternPage(LanternLink link, TableauSharing sharing, LiveStateController liveState, SceneRealiser realiser, HouseVouching vouching, ConsentGate consent) : ISettingsPage
{
    private const float LargestYardRadius = 30f;
    private const int NameLength = 32;
    private static readonly TimeSpan OwnedReadingInterval = TimeSpan.FromSeconds(5);

    private string inviteCode = string.Empty;
    private string deviceName = string.Empty;
    private string characterNickname = string.Empty;
    private string venueName = string.Empty;
    private int troupeIndex;
    private IReadOnlyList<OwnedEstate> owned = [];
    private DateTime ownedReadAt = DateTime.MinValue;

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
        ImGui.TextWrapped("Lantern sends a stage's scene to its guests. Linking opens the website: sign in with Discord and press Link. No password in the game.");
        Kit.MutedWrapped(link.IsPlayingACharacter
            ? "Your current character is added too."
            : "Log in to a character first. It's added as you link.");
        ImGui.Spacing();
        using (var grid = new PropertyGrid("linking"))
        {
            if (grid.Shown)
            {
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
        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Copy, "Copy your handle"))
        {
            ImGui.SetClipboardText(me.Account.Handle);
        }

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
        if (Kit.IconTextButton(FontAwesomeIcon.Sync, "Refresh", "Reloads account, groups and stages from Lantern."))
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
            using var table = ImRaii.Table("troupes", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
            if (table)
            {
                ImGui.TableSetupColumn("Group", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Your role", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(120f));
                ImGui.TableSetupColumn("What it shows you", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(150f));
                ImGui.TableHeadersRow();
                foreach (var troupe in me.Troupes)
                {
                    using var id = ImRaii.PushId(troupe.TroupeId.ToString());
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(SharingPhrases.GroupName(troupe));
                    ImGui.TableNextColumn();
                    if (!troupe.Personal)
                    {
                        ImGui.TextColored(troupe.MayRegisterVenues ? Palette.Accent : Palette.Muted, SharingPhrases.RoleName(troupe.Role));
                    }

                    ImGui.TableNextColumn();
                    if (!troupe.IsOwnHouse)
                    {
                        DrawWhatTheGroupShows(troupe);
                    }
                }
            }

            Kit.MutedWrapped("Pausing hides a group's stages without leaving it. Pauses and grants follow your account.");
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

    // Pause takes effect at once, here and at the group's venue the player may be standing in.
    private void DrawWhatTheGroupShows(TroupeMembership troupe)
    {
        var choice = consent.Book.ChoiceAbout(troupe.TroupeId);
        if (choice.Paused)
        {
            if (Kit.IconButton(FontAwesomeIcon.Play, $"Resume {troupe.Name}", colour: Palette.Caution))
            {
                consent.Pause(troupe.TroupeId, false);
            }

            ImGui.SameLine();
            Kit.Muted("Paused");
            return;
        }

        if (Kit.IconButton(FontAwesomeIcon.Pause, $"Pause {troupe.Name}: hides its stages"))
        {
            consent.Pause(troupe.TroupeId, true);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.SlidersH, $"What {troupe.Name} may change for you", lit: choice.Grants is not null))
        {
            ImGui.OpenPopup("group-grants");
        }

        ImGui.SameLine();
        Kit.Muted(choice.Grants is null ? "Usual" : "Own grants");
        using var popup = ImRaii.Popup("group-grants");
        if (popup)
        {
            Kit.Heading($"What {troupe.Name} may change for you");
            ConsentChoices.DrawGroupGrants(consent, troupe.TroupeId);
        }
    }

    private void DrawWhatIsHere()
    {
        if (link.Here.Count == 0)
        {
            Kit.Muted("No stage of your groups here.");
            return;
        }

        foreach (var sighting in link.Here)
        {
            var where = sighting.IsInsideTheHouse ? "You're inside" : $"In this ward, plot {sighting.House.Plot + 1}:";
            ImGui.TextWrapped($"{where} {sighting.Name}, a stage of {sighting.TroupeName}.");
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
        if (location.Kind is not (StageKind.Interior or StageKind.Yard))
        {
            return;
        }

        var house = new HouseAddress((int)location.WorldId, (int)location.TerritoryType, location.Ward, location.Plot);
        var ownsIt = OwnsTheHouse(house);
        if ((hosting.Length == 0 && !ownsIt) || link.Here.Any(sighting => sighting.House == house))
        {
            return;
        }

        ImGui.Spacing();
        Kit.Heading("Register this house as a stage");
        Kit.MutedWrapped(hosting.Length > 0
            ? $"Ward {location.Ward + 1}, plot {location.Plot + 1}. Visiting members are asked to see your changes."
            : $"Ward {location.Ward + 1}, plot {location.Plot + 1}. As your own house, visiting pairs are asked to see your changes.");
        troupeIndex = Math.Clamp(troupeIndex, 0, Math.Max(0, hosting.Length - 1));
        using (var grid = new PropertyGrid("venue"))
        {
            if (grid.Shown)
            {
                if (hosting.Length > 0)
                {
                    PropertyGrid.Row("Group");
                    ImGui.Combo("##troupe", ref troupeIndex, hosting.Select(SharingPhrases.GroupName).ToArray(), hosting.Length);
                }

                PropertyGrid.Row("Stage name");
                ImGui.InputTextWithHint("##venue-name", "stage name", ref venueName, 64);
            }
        }

        if (hosting.Length > 0 && Kit.Button("Register stage", whyNot: venueName.Trim().Length > 0 ? null : "Name the stage."))
        {
            link.RegisterVenue(hosting[troupeIndex].TroupeId, venueName, house, YardOfTheOpenStage());
        }

        if (ownsIt)
        {
            DrawOwnHouseOffer(me, house, besideAnother: hosting.Length > 0);
        }
    }

    // Your own house is the one your pairs see. Registering it there needs no pair yet, and no name unless you want one.
    private void DrawOwnHouseOffer(Me me, HouseAddress house, bool besideAnother)
    {
        if (besideAnother)
        {
            ImGui.SameLine();
        }

        var name = venueName.Trim().Length > 0 ? venueName : $"{me.Account.DisplayName}'s house";
        if (Kit.IconTextButton(FontAwesomeIcon.Home, "Register as my own house", $"Named \"{name}\". Only your pairs are asked to see it. Add them on the Pairs tab.", colour: Palette.Accent))
        {
            link.RegisterAsOwnHouse(name, house, YardOfTheOpenStage());
        }
    }

    // Read from the game every few seconds rather than every frame. It has the estates only some time after login.
    private bool OwnsTheHouse(HouseAddress house)
    {
        if (DateTime.UtcNow - ownedReadAt > OwnedReadingInterval)
        {
            (owned, ownedReadAt) = (OwnedEstates.ToVouchFor(EstateReader.Read()), DateTime.UtcNow);
        }

        return owned.Any(estate => estate.House == house && estate.Kind is EstateKind.Personal or EstateKind.Shared);
    }

    private VenueYard? YardOfTheOpenStage() =>
        realiser.Land is { } land ? new VenueYard([land.Middle.X, 0f, land.Middle.Y], MathF.Min(land.Radius, LargestYardRadius)) : null;
}
