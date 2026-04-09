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

    public PlaybillWindow(ConsentGate consent, SceneRealiser realiser, LanternLink link, IPluginLog log, Action openSettings)
        : base("Phantasmagoria — playbill###phantasmagoria-playbill", log)
    {
        this.consent = consent;
        this.realiser = realiser;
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
        visit.VenueName == visit.TroupeName ? $"{visit.VenueName}, a Phantasmagoria venue" : $"{visit.VenueName}, a venue of {visit.TroupeName}";

    private static bool IsOpenToEveryone(Visit visit) => visit.Access == VenueAccess.Public;

    protected override void DrawContents()
    {
        switch (consent.Visit)
        {
            case null:
                Kit.EmptyState(FontAwesomeIcon.Moon, "Nothing is being changed here", "No venue is changing what you see in this place. When you visit a venue of one of your groups, or one that is open to everyone, its playbill appears here.");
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
                    ? $"You are at {Introduce(visit)}, and see it as it really is."
                    : $"You left {Introduce(visit)}; nothing of theirs is shown.");
                if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join", "See what the hosts have staged here.", colour: Palette.Base, fill: Palette.Accent))
                {
                    consent.JoinThisVisit();
                }

                break;
            case { } visit:
                DrawHeading(visit, FontAwesomeIcon.Ban, Palette.Muted, "Never joined");
                ImGui.TextWrapped(IsOpenToEveryone(visit)
                    ? $"This is {Introduce(visit)}. You chose never to join here, so nothing of theirs is shown."
                    : $"This is {Introduce(visit)}. You chose never to join {visit.TroupeName}, so nothing of theirs is shown.");
                if (ImGui.Button("Let them ask again"))
                {
                    consent.AskAgain();
                }

                break;
        }

        ImGui.Spacing();
        ImGui.Separator();
        DrawGrants();
        ImGui.Separator();
        Kit.Notice(FontAwesomeIcon.PowerOff, "\"/phantasm off\" restores the real world at once, anywhere.", Palette.Muted);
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
        DrawHeading(visit, FontAwesomeIcon.QuestionCircle, Palette.Caution, "Asking to join");
        if (IsOpenToEveryone(visit))
        {
            DrawThePublicQuestion(visit);
            return;
        }

        ImGui.TextWrapped($"This is {Introduce(visit)}. Its hosts would like to change what you see here: the furnishings, lights, effects, sky and weather of this house and its yard. Only what you see is affected, and only while you are here.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join this visit", "See the show now. You are asked again next time.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button($"Always join {visit.TroupeName}", "See this group's venues without being asked."))
        {
            consent.AlwaysJoin();
        }

        if (Kit.Button("Not now", "See this place as it really is. You are asked again next time."))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (Kit.Button($"Never for {visit.TroupeName}", "Never be shown or asked by this group. You can change your mind here.", colour: Palette.Bad))
        {
            consent.NeverJoin();
        }
    }

    // A venue reached as the public is answered for by itself: joining it, or refusing it, says nothing about any other.
    private void DrawThePublicQuestion(Visit visit)
    {
        var asksEachVisit = consent.Book.Venues.ContainsKey(visit.VenueId);
        ImGui.TextWrapped($"{visit.VenueName} is open to everyone. Join to see what its hosts have staged: the furnishings, lights, effects, sky and weather of this house and its yard. Only what you see is affected, and only while you are here.");
        Kit.MutedWrapped(asksEachVisit
            ? "You asked to be asked here on every visit."
            : "Once you join, this venue does not ask again. You can change that here at any time.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join", asksEachVisit ? "See the show now. You are asked again next time." : "See the show now, and on later visits without being asked.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button("Not now", "See this place as it really is. You are asked again next time."))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (Kit.Button("Never here", "Never be shown or asked by this venue. You can change your mind here.", colour: Palette.Bad))
        {
            consent.NeverJoin();
        }
    }

    private void DrawTheShow(Visit visit)
    {
        DrawHeading(visit, FontAwesomeIcon.Eye, Palette.Good, "Watching");
        ImGui.TextWrapped(visit.IsOnThePremises
            ? $"You are at {Introduce(visit)}. Its hosts are changing what you see."
            : $"{Introduce(visit)} is in this ward. Its hosts change how its yard looks to you as you come near.");

        var whole = realiser.Editor.Current;
        var shown = realiser.Shown;
        var withheld = consent.WithheldFrom(whole);
        if (consent.IsCutOff)
        {
            Kit.Notice(FontAwesomeIcon.Unlink, "Nothing is shown: the line to Lantern is down, so you see the real world until it returns.", Palette.Caution);
        }
        else if (shown.IsEmpty && withheld.Count == 0)
        {
            Kit.Muted("Nothing is being shown at the moment.");
        }
        else
        {
            DrawWhatIsShown(shown, withheld);
        }

        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.SignOutAlt, "Leave", "Stop seeing this venue's show for this visit. Also: /phantasm leave"))
        {
            consent.Leave();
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

    private static void DrawWhatIsShown(Scene shown, IReadOnlyList<SceneKind> withheld)
    {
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
                ImGui.TextColored(Palette.Muted, "Withheld by your choice");
            }
            else
            {
                ImGui.TextColored(Palette.Good, Describe(kind, shown));
            }
        }
    }

    private void DrawGrants()
    {
        Kit.Heading("What a venue you have joined may change for you");
        ConsentChoices.DrawGrants(consent);
        Kit.MutedWrapped("These choices are kept on this computer and apply to every venue.");
    }

    private static string Describe(SceneKind kind, Scene scene) => kind switch
    {
        SceneKind.Furnishings => $"Showing {scene.Furnishings.Count}",
        SceneKind.Lights => $"Showing {scene.Lights.Count}",
        SceneKind.Effects => $"Showing {scene.Effects.Count}",
        _ => "Showing",
    };
}
