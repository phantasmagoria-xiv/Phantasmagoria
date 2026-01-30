using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class LanternSection(LanternLink link, TableauSharing sharing, LiveStateController liveState, SceneRealiser realiser) : IProofSection
{
    private const float LargestYardRadius = 30f;
    private const int NameLength = 32;

    private string serverAddress = link.Settings.ServerAddress;
    private string inviteCode = string.Empty;
    private string pluginName = string.Empty;
    private string characterNickname = string.Empty;
    private string venueName = string.Empty;
    private int troupeIndex;

    public string Title => "Lantern (sharing)";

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
            ImGui.TextWrapped($"Problem: {problem}");
        }
    }

    private void DrawUnlinked()
    {
        if (ImGui.InputText("Lantern address", ref serverAddress, 256))
        {
            link.UseServer(serverAddress);
        }

        ImGui.InputTextWithHint("Name for this plugin", "Home computer", ref pluginName, NameLength);
        if (ImGui.Button("Link this plugin"))
        {
            link.BeginLinking(pluginName);
        }

        ImGui.TextWrapped("Linking opens Lightbox in your browser. Sign in there with Discord and approve the code shown here; no password is typed into the game.");
    }

    private void DrawAwaitingApproval()
    {
        if (link.CodeToApprove is not { } code)
        {
            ImGui.Text("Asking Lantern for a code…");
        }
        else
        {
            ImGui.TextWrapped($"Lightbox has opened in your browser. Sign in there and approve the code  {code}");
            using (new DisabledUnless(link.ApprovalPage is not null))
            {
                if (ImGui.Button("Open Lightbox again"))
                {
                    link.OpenApprovalPage();
                }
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
        if (link.Me is not { } me)
        {
            ImGui.Text("Linked. Reaching Lantern…");
            DrawRefreshAndUnlink();
            return;
        }

        ImGui.Text($"Linked as {me.Account.DisplayName} ({me.Account.Handle})");
        DrawRefreshAndUnlink();
        ImGui.Separator();
        if (!DrawCharacter())
        {
            return;
        }

        ImGui.Separator();
        DrawTroupes(me);
        ImGui.Separator();
        DrawWhatIsHere();
        DrawSharedStage();
        DrawVenueRegistration(me);
    }

    private bool DrawCharacter()
    {
        switch (link.CharacterIsAdded)
        {
            case true:
                ImGui.Text("This character is added to your account.");
                return true;
            case false:
                ImGui.TextWrapped("This character is not added to your account. Phantasmagoria shares nothing and tells Lantern nothing while you play it.");
                ImGui.InputTextWithHint("Nickname", "Main", ref characterNickname, NameLength);
                if (ImGui.Button("Add this character"))
                {
                    link.AddThisCharacter(characterNickname);
                    characterNickname = string.Empty;
                }

                ImGui.TextWrapped("The nickname is how Lightbox lists this character. Lantern is never told its real name.");

                return false;
            default:
                ImGui.Text(link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to use Lantern.");
                return false;
        }
    }

    private void DrawRefreshAndUnlink()
    {
        if (ImGui.Button("Refresh##lantern"))
        {
            link.Refresh();
        }

        ImGui.SameLine();
        if (ImGui.Button("Unlink"))
        {
            link.Unlink();
        }
    }

    private void DrawTroupes(Me me)
    {
        ImGui.Text(me.Troupes.Count == 0 ? "You are in no troupes yet." : "Your troupes:");
        foreach (var troupe in me.Troupes)
        {
            ImGui.BulletText($"{troupe.Name} ({troupe.Role})");
        }

        ImGui.InputTextWithHint("##troupe-invite", "troupe invite code", ref inviteCode, 32);
        ImGui.SameLine();
        using (new DisabledUnless(inviteCode.Trim().Length > 0))
        {
            if (ImGui.Button("Join troupe"))
            {
                link.RedeemTroupeInvite(inviteCode);
                inviteCode = string.Empty;
            }
        }
    }

    private void DrawWhatIsHere()
    {
        if (link.Here.Count == 0)
        {
            ImGui.Text("None of your troupes has a venue here.");
            return;
        }

        foreach (var sighting in link.Here)
        {
            var where = sighting.IsInsideTheHouse ? "You are inside" : $"In this ward, plot {sighting.House.Plot + 1}:";
            ImGui.Text($"{where} {sighting.Name}, a venue of {sighting.TroupeName}.");
        }
    }

    private void DrawSharedStage()
    {
        if (sharing.Stage is not { } stage)
        {
            return;
        }

        ImGui.Separator();
        ImGui.TextWrapped(SharingStatus(stage));
        DrawLiveLine(stage);

        using (new DisabledUnless(!sharing.IsBusy))
        {
            DrawSharingActions(stage);
            if (ImGui.Button("Check again"))
            {
                sharing.CheckAgain();
            }
        }

        if (sharing.Notice is { } notice)
        {
            ImGui.TextWrapped(notice);
        }
    }

    private void DrawLiveLine(SharedStage stage)
    {
        if (stage.MayPublish)
        {
            var editLive = link.Settings.EditLive;
            if (ImGui.Checkbox("Edit live: everyone present sees each change as I make it", ref editLive))
            {
                link.EditLive(editLive);
            }
        }

        ImGui.TextWrapped(sharing.IsLive
            ? stage.MayPublish ? $"Live line open.{Watching(sharing.Audience)}" : "Live line open: the hosts' changes appear as they make them."
            : "No live line to Lantern right now; changes arrive when it returns.");
    }

    private static string Watching(int? audience) => audience switch
    {
        null => string.Empty,
        1 => " Only you are here.",
        var people => $" {people} people are here, you among them.",
    };

    private string SharingStatus(SharedStage stage)
    {
        var what = stage.StageName == "yard" ? "The yard" : "This room";
        if (sharing.IsBusy)
        {
            return $"{what} of {stage.VenueName}: asking Lantern…";
        }

        return (sharing.Standing, stage.MayPublish) switch
        {
            (Standing.InStep, _) when sharing.IsEditingLive => $"{what} of {stage.VenueName} is live: what you change here, everyone present sees.",
            (Standing.InStep, _) => $"{what} of {stage.VenueName} shows the published version, revision {sharing.LatestOnLantern}.",
            (Standing.NeverPublished, true) => $"{what} of {stage.VenueName} has not been published. Members see nothing here yet.",
            (Standing.NeverPublished, false) => $"The hosts of {stage.VenueName} have not published anything for this stage.",
            (Standing.UnpublishedChanges, true) => $"You have changes here that members of {stage.TroupeName} cannot see yet.",
            (Standing.UnpublishedChanges, false) => "You have changed this stage for yourself only. The hosts' version returns when they publish again.",
            (Standing.NewerOnLantern, _) => $"Revision {sharing.LatestOnLantern} was published while you had unpublished changes of your own.",
            _ => string.Empty,
        };
    }

    private void DrawSharingActions(SharedStage stage)
    {
        var standing = sharing.Standing;
        var hasSomethingToPublish = standing != Standing.NeverPublished || !realiser.Editor.Current.IsEmpty;
        if (stage.MayPublish && standing != Standing.InStep && hasSomethingToPublish)
        {
            var label = standing == Standing.NewerOnLantern ? "Publish mine over it" : $"Publish to {stage.TroupeName}";
            if (ImGui.Button(label))
            {
                sharing.Publish();
            }

            ImGui.SameLine();
        }

        if (standing is Standing.UnpublishedChanges or Standing.NewerOnLantern)
        {
            if (ImGui.Button("Return to the published version"))
            {
                sharing.ReturnToThePublishedVersion();
            }

            ImGui.SameLine();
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

        ImGui.Separator();
        ImGui.Text($"Register this house (ward {location.Ward + 1}, plot {location.Plot + 1}) as a venue:");
        troupeIndex = Math.Clamp(troupeIndex, 0, hosting.Length - 1);
        ImGui.Combo("Troupe", ref troupeIndex, hosting.Select(troupe => troupe.Name).ToArray(), hosting.Length);
        ImGui.InputTextWithHint("##venue-name", "venue name", ref venueName, 64);
        ImGui.SameLine();
        using (new DisabledUnless(venueName.Trim().Length > 0))
        {
            if (ImGui.Button("Register venue"))
            {
                link.RegisterVenue(hosting[troupeIndex].TroupeId, venueName, house, YardOfTheOpenStage());
            }
        }
    }

    private VenueYard? YardOfTheOpenStage() =>
        realiser.Stage is { Location.Kind: StageKind.Yard } && realiser.Editor.Current.Reach is { } reach
            ? new VenueYard(
                [reach.Centre.X, reach.Centre.Y, reach.Centre.Z],
                MathF.Min(reach.FullRadius + reach.FadeDistance, LargestYardRadius))
            : null;
}
