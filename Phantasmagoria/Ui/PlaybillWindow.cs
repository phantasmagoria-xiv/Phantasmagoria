using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// The audience's view: whether anything here is being changed, by whom, which kinds, and how to stop it.
internal sealed class PlaybillWindow : ThemedWindow
{
    private readonly ConsentGate consent;
    private readonly SceneRealiser realiser;
    private readonly VenueReport report;
    private readonly SetupWindow setup;
    private readonly LanternLink lantern;

    private readonly ProjectionAnchors anchors;

    public PlaybillWindow(ConsentGate consent, SceneRealiser realiser, LanternLink link, SetupWindow setup, IPluginLog log, Action openSettings, ProjectionAnchors anchors)
        : base("Phantasmagoria — playbill###phantasmagoria-playbill", log)
    {
        this.consent = consent;
        this.realiser = realiser;
        this.setup = setup;
        this.anchors = anchors;
        lantern = link;
        report = new VenueReport(link);
        Size = new Vector2(440f, 420f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(380f, 240f) };
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            ShowTooltip = () => ImGui.SetTooltip("Settings and your Lantern account"),
            Click = _ => openSettings(),
        });
    }

    public static string Introduce(Visit visit) =>
        visit.IsSite ? $"{visit.VenueName}, a Projection Anchor of {visit.TroupeName}"
        : visit.VenueName == visit.TroupeName ? $"{visit.VenueName}, a Phantasmagoria venue"
        : $"{visit.VenueName}, a venue of {visit.TroupeName}";

    private static bool IsOpenToEveryone(Visit visit) => visit.Access == VenueAccess.Public;

    // What a venue's hosts change: a house and its yard, or the ground inside an anchor's outline.
    private static string WhereOf(Visit visit) => visit.IsSite ? "inside its outline" : "of this house and yard";

    protected override void DrawContents()
    {
        AnnouncementBanner.Draw(lantern);
        setup.DrawReminder();
        switch (consent.Visit)
        {
            case null:
                Kit.EmptyState(FontAwesomeIcon.Moon, "Nothing changed here", "At a group or public venue, this shows what it changes and lets you join or leave.");
                break;
            case { Attendance: Attendance.Asked } visit:
                DrawTheQuestion(visit);
                break;
            case { Attendance: Attendance.Joined } visit:
                DrawTheShow(visit);
                break;
            case { Attendance: Attendance.Left } visit:
                DrawHeading(visit, FontAwesomeIcon.EyeSlash, Palette.Muted, "Not watching");
                ImGui.TextWrapped(visit.IsOnThePremises
                    ? $"You're at {Introduce(visit)}. You see it unchanged."
                    : $"You left {Introduce(visit)}.");
                if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join", colour: Palette.Base, fill: Palette.Accent))
                {
                    consent.JoinThisVisit();
                }

                break;
            case { Attendance: Attendance.Paused } visit:
                DrawHeading(visit, FontAwesomeIcon.Pause, Palette.Muted, "Paused");
                ImGui.TextWrapped(IsOpenToEveryone(visit)
                    ? $"This is {Introduce(visit)}. {visit.TroupeName} is paused: its venues stay hidden until you resume."
                    : $"This is {Introduce(visit)}. {visit.TroupeName} is paused: its venues stay hidden until you resume. You stay in the group.");
                if (Kit.IconTextButton(FontAwesomeIcon.Play, $"Resume {visit.TroupeName}", "Applies on all your devices."))
                {
                    consent.Pause(visit.TroupeId, false);
                }

                break;
            case { IsSite: true, Access: VenueAccess.Public } visit when consent.Book.PublicSites == Joining.Never:
                DrawHeading(visit, FontAwesomeIcon.Ban, Palette.Muted, "Never joining");
                ImGui.TextWrapped($"This is {Introduce(visit)}, open to everyone. You turned off asking about public Projection Anchors.");
                if (ImGui.Button("Ask me about them again"))
                {
                    consent.AtPublicSites(Joining.Ask);
                }

                break;
            case { } visit:
                DrawHeading(visit, FontAwesomeIcon.Ban, Palette.Muted, "Never joining");
                var refusesTheTroupe = consent.Book.Troupes.GetValueOrDefault(visit.TroupeId) == Joining.Never;
                ImGui.TextWrapped(IsOpenToEveryone(visit) && !refusesTheTroupe
                    ? $"This is {Introduce(visit)}. You chose never to join here."
                    : $"This is {Introduce(visit)}. You chose never to join {visit.TroupeName}.");
                if (ImGui.Button("Ask me again"))
                {
                    consent.AskAgain();
                }

                break;
        }

        DrawNearby();

        ImGui.Spacing();
        ImGui.Separator();
        DrawGrants();
        ImGui.Separator();
        Kit.Notice(FontAwesomeIcon.PowerOff, "\"/phantasm off\" hides everything at once.", Palette.Muted);
        if (consent.Visit is { } reportable)
        {
            ImGui.Spacing();
            report.Draw(reportable);
        }
    }

    private static void DrawHeading(Visit visit, FontAwesomeIcon icon, Vector4 colour, string standing)
    {
        Kit.Icon(icon, colour);
        ImGui.SameLine();
        ImGui.TextColored(Palette.Accent, visit.VenueName);
        ImGui.SameLine();
        Kit.Muted($"· {standing}");
    }

    private void DrawTheQuestion(Visit visit)
    {
        DrawHeading(visit, FontAwesomeIcon.QuestionCircle, Palette.Caution, visit.IsSite ? "Join this stage?" : "Join this venue?");
        if (visit is { IsSite: true, Access: VenueAccess.Public })
        {
            DrawThePublicSiteQuestion(visit);
            return;
        }

        if (IsOpenToEveryone(visit))
        {
            DrawThePublicQuestion(visit);
            return;
        }

        ImGui.TextWrapped($"This is {Introduce(visit)}. Its hosts want to change the furnishings, lights, effects, sky and weather {WhereOf(visit)}, only for you and only while you're here.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join this visit", "Asks again next time.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button($"Always join {visit.TroupeName}"))
        {
            consent.AlwaysJoin();
        }

        if (Kit.Button("Not now", "Asks again next time."))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (Kit.Button($"Never for {visit.TroupeName}", "Hides this group and stops asking. Undo here.", colour: Palette.Bad))
        {
            consent.NeverJoin();
        }
    }

    // A venue reached as the public is answered for by itself: joining it, or refusing it, says nothing about any other.
    private void DrawThePublicQuestion(Visit visit)
    {
        var asksEachVisit = consent.Book.Venues.ContainsKey(visit.VenueId);
        ImGui.TextWrapped($"{visit.VenueName} is open to everyone. Join to see its changes to the furnishings, lights, effects, sky and weather of this house and yard, only for you and only while you're here.");
        Kit.MutedWrapped(asksEachVisit
            ? "Asks on every visit."
            : "Once joined, it won't ask again.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join", asksEachVisit ? "Asks again next time." : "Also joins on later visits.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button("Not now", "See this place as it normally looks. You'll be asked again next time."))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (Kit.Button("Never here", "Hides this venue and stops asking. Undo here.", colour: Palette.Bad))
        {
            consent.NeverJoin();
        }
    }

    // A public open-world stage stands where anyone walks, so it asks on every visit and never joins by itself. The player
    // may refuse it, every stage of its group, or every public stage.
    private void DrawThePublicSiteQuestion(Visit visit)
    {
        ImGui.TextWrapped($"{visit.VenueName} is a public stage of {visit.TroupeName}. Join to see its furnishings, lights, effects, sky and weather inside its outline, only for you and only while you're here. Nothing on it is solid.");
        if (visit.HoldsAdult)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, "Marked as adult content. Shown only if you allow it below and your account is confirmed adult.", Palette.Caution);
        }

        Kit.MutedWrapped("Asks on every visit.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join", "Asks again next time.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button("Not now", "See this place as it normally looks. You'll be asked again next time."))
        {
            consent.Leave();
        }

        if (Kit.Button("Never here", "Hides this stage and stops asking. Undo here.", colour: Palette.Bad))
        {
            consent.NeverJoin();
        }

        ImGui.SameLine();
        if (Kit.Button($"Never from {visit.TroupeName}", "Hides all this group's stages and stops asking. Undo here.", colour: Palette.Bad))
        {
            consent.NeverJoinTheTroupe();
        }
    }

    private void DrawTheShow(Visit visit)
    {
        DrawHeading(visit, FontAwesomeIcon.Eye, Palette.Good, "Watching");
        ImGui.TextWrapped(visit.IsSite
            ? $"You're at {Introduce(visit)}."
            : visit.IsOnThePremises
            ? $"You're at {Introduce(visit)}."
            : $"{Introduce(visit)} is in this ward. Its yard changes when you're near.");

        var whole = realiser.Editor.Current;
        var shown = realiser.Shown;
        var withheld = consent.WithheldFrom(whole);
        if (consent.IsCutOff)
        {
            Kit.Notice(FontAwesomeIcon.Unlink, "Nothing shown: the connection to Lantern is down.", Palette.Caution);
        }
        else if (shown.IsEmpty && withheld.Count == 0)
        {
            Kit.Muted("Nothing shown right now.");
        }
        else
        {
            DrawWhatIsShown(shown, withheld);
        }

        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.SignOutAlt, "Leave", "For this visit. Also: /phantasm leave"))
        {
            consent.Leave();
        }

        // A public open-world stage is never joined without asking.
        if (visit is { IsSite: true, Access: VenueAccess.Public })
        {
            return;
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.Pause, $"Pause {visit.TroupeName}", "Hides this group's venues until you resume, on all your devices."))
        {
            consent.Pause(visit.TroupeId, true);
        }

        ImGui.SameLine();
        var choices = IsOpenToEveryone(visit) ? consent.Book.Venues : consent.Book.Troupes;
        var always = choices.TryGetValue(visit.ChoiceKey, out var chosen) && chosen == Joining.Always;
        if (ImGui.Checkbox(IsOpenToEveryone(visit) ? "Always join here" : $"Always join {visit.TroupeName}", ref always))
        {
            if (always)
            {
                consent.AlwaysJoin();
            }
            else
            {
                consent.AskEachVisit();
            }
        }
    }

    // Penumbra hands the game the plugin's own files. Without it posters, signs, the group's models and pictures on
    // furnishings can't be drawn.
    public Func<bool> HasPenumbra { get; set; } = () => true;

    private void DrawWhatIsShown(Scene shown, IReadOnlyList<SceneKind> withheld)
    {
        if (!HasPenumbra() && shown.Furnishings.Exists(item => item.Model is { IsPoster: true } or { IsText: true } or { IsMade: true } or { IsCovered: true }))
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, "Pictures, signs and models here need Penumbra, which is missing or off.", Palette.Caution);
        }

        using var table = ImRaii.Table("shown", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("standing", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(150f));
        foreach (var kind in Grants.Kinds)
        {
            var isWithheld = withheld.Contains(kind);
            if (!isWithheld && !Grants.Uses(shown, kind))
            {
                continue;
            }

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(ConsentChoices.NameOf(kind));
            ImGui.TableNextColumn();
            if (isWithheld)
            {
                ImGui.TextColored(Palette.Muted, "Off by your choice");
            }
            else if (consent.ShowsOnlyBecauseTheyHost(kind))
            {
                ImGui.TextColored(Palette.Good, "Shown: you host here");
                Kit.Tip("Off for venues you visit, but you can edit this stage.");
            }
            else
            {
                ImGui.TextColored(Palette.Good, Describe(kind, shown));
            }
        }
    }

    // The Projection Anchors around the player in the open world: noticed a little way outside their outlines, joined only
    // on stepping inside one.
    private void DrawNearby()
    {
        if (!realiser.IsInTheOpenWorld || anchors.Feet is not { } feet)
        {
            return;
        }

        var nearby = anchors.Tracker.Nearby;
        ImGui.Spacing();
        Kit.Heading("Projection Anchors nearby");
        if (nearby.Count == 0)
        {
            Kit.Muted("None here.");
        }

        foreach (var site in nearby)
        {
            var anchor = anchors.Lantern.SightingOf(site.Id)?.Anchor;
            var inside = site.InsideBy(feet);
            Kit.Icon(FontAwesomeIcon.MapMarkerAlt, site.Id == anchors.Here?.Id ? Palette.Accent : Palette.Muted);
            ImGui.SameLine();
            ImGui.TextUnformatted(anchor?.Name ?? "A stage");
            ImGui.SameLine();
            Kit.Muted(inside >= 0f ? "· you're on it" : $"· {-inside:0} yalms away{(anchor is null ? string.Empty : $", of {anchor.TroupeName}")}");
        }

        var asks = consent.Book.PublicSites != Joining.Never;
        if (ImGui.Checkbox("Ask me about public anchors", ref asks))
        {
            consent.AtPublicSites(asks ? Joining.Ask : Joining.Never);
        }

        Kit.Tip("Off: public stages never ask or show. Your groups' stages still do.");
    }

    private void DrawGrants()
    {
        Kit.Heading("What venues you join may change for you");
        ConsentChoices.DrawGrants(consent);
        Kit.MutedWrapped("Saved on this computer, for every venue. Set a group's own on the Lantern tab in Settings.");
    }

    private static string Describe(SceneKind kind, Scene scene) => kind switch
    {
        SceneKind.Furnishings => $"Showing {scene.Furnishings.Count}",
        SceneKind.Lights => $"Showing {scene.Lights.Count}",
        SceneKind.Effects => $"Showing {scene.Effects.Count}",
        SceneKind.Blocking => $"{scene.Furnishings.Count(item => item.Collides)} solid",
        SceneKind.Pictures => $"Showing {scene.Lights.Count(light => light.Picture is not null) + scene.Furnishings.Count(item => item.Model.Picture is not null)}",
        SceneKind.Models => $"Showing {scene.Furnishings.Count(item => item.Model.IsMade)}",
        SceneKind.Text => $"Showing {scene.Furnishings.Count(item => item.Model.IsText)}",
        _ => "Showing",
    };
}
