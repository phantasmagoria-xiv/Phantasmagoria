using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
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

    public PlaybillWindow(ConsentGate consent, SceneRealiser realiser, IPluginLog log, Action openSettings)
        : base("Phantasmagoria — playbill###phantasmagoria-playbill", log)
    {
        this.consent = consent;
        this.realiser = realiser;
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

    public static string NameOf(SceneKind kind) => kind switch
    {
        SceneKind.Environment => "Sky, fog and light of the place",
        SceneKind.TimeAndWeather => "Time of day and weather",
        SceneKind.Furnishings => "Furnishings",
        SceneKind.Lights => "Lights",
        SceneKind.Effects => "Effects",
        _ => kind.ToString(),
    };

    public static string Introduce(Visit visit) =>
        visit.VenueName == visit.TroupeName ? $"{visit.VenueName}, a Phantasmagoria venue" : $"{visit.VenueName}, a venue of {visit.TroupeName}";

    protected override void DrawContents()
    {
        switch (consent.Visit)
        {
            case null:
                Kit.EmptyState(FontAwesomeIcon.Moon, "Nothing is being changed here", "No troupe is changing what you see in this place. When you visit one of your troupes' venues, its playbill appears here.");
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
                ImGui.TextWrapped($"This is {Introduce(visit)}. You chose never to join {visit.TroupeName}, so nothing of theirs is shown.");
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
        ImGui.TextWrapped($"This is {Introduce(visit)}. Its hosts would like to change what you see here: the furnishings, lights, effects, sky and weather of this house and its yard. Only what you see is affected, and only while you are here.");
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Play, "Join this visit", "See the show now. You are asked again next time.", colour: Palette.Base, fill: Palette.Accent))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (Kit.Button($"Always join {visit.TroupeName}", "See this troupe's venues without being asked."))
        {
            consent.AlwaysJoin();
        }

        if (Kit.Button("Not now", "See this place as it really is. You are asked again next time."))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (Kit.Button($"Never for {visit.TroupeName}", "Never be shown or asked by this troupe. You can change your mind here.", colour: Palette.Bad))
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
        var always = consent.Book.Troupes.TryGetValue(visit.TroupeId, out var chosen) && chosen == Joining.Always;
        if (ImGui.Checkbox($"Always join {visit.TroupeName}", ref always))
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
            ImGui.TextUnformatted(NameOf(kind));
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
        Kit.Heading("What a troupe you have joined may change for you");
        foreach (var kind in Grants.Kinds)
        {
            var allowed = consent.Book.Grants.Allows(kind);
            if (ImGui.Checkbox(NameOf(kind), ref allowed))
            {
                consent.Grant(kind, allowed);
            }
        }

        Kit.MutedWrapped("These choices are kept on this computer and apply to every troupe.");
    }

    private static string Describe(SceneKind kind, Scene scene) => kind switch
    {
        SceneKind.Furnishings => $"Showing {scene.Furnishings.Count}",
        SceneKind.Lights => $"Showing {scene.Lights.Count}",
        SceneKind.Effects => $"Showing {scene.Effects.Count}",
        _ => "Showing",
    };
}
