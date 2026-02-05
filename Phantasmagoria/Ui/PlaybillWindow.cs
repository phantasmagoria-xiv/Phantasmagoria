using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;

namespace Phantasmagoria.Ui;

// The audience's view: whether anything here is being changed, by whom, which kinds, and how to stop it.
internal sealed class PlaybillWindow : Window
{
    private readonly ConsentGate consent;
    private readonly SceneRealiser realiser;

    public PlaybillWindow(ConsentGate consent, SceneRealiser realiser)
        : base("Phantasmagoria — playbill")
    {
        this.consent = consent;
        this.realiser = realiser;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(380, 220) };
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

    public override void Draw()
    {
        switch (consent.Visit)
        {
            case null:
                ImGui.TextWrapped("No troupe is changing anything here.");
                break;
            case { Attendance: Attendance.Asked } visit:
                DrawTheQuestion(visit);
                break;
            case { Attendance: Attendance.Joined } visit:
                DrawTheShow(visit);
                break;
            case { Attendance: Attendance.Left } visit:
                ImGui.TextWrapped(visit.IsOnThePremises
                    ? $"You are at {Introduce(visit)}, and see it as it really is."
                    : $"You left {Introduce(visit)}; nothing of theirs is shown.");
                if (ImGui.Button("Join"))
                {
                    consent.JoinThisVisit();
                }

                break;
            case { } visit:
                ImGui.TextWrapped($"This is {Introduce(visit)}. You chose never to join {visit.TroupeName}, so nothing of theirs is shown.");
                if (ImGui.Button("Let them ask again"))
                {
                    consent.AskAgain();
                }

                break;
        }

        ImGui.Separator();
        DrawGrants();
        ImGui.Separator();
        ImGui.TextWrapped("\"/phantasm off\" restores the real world at once, anywhere.");
    }

    private void DrawTheQuestion(Visit visit)
    {
        ImGui.TextWrapped($"This is {Introduce(visit)}. Its hosts would like to change what you see here: the furnishings, lights, effects, sky and weather of this house and its yard. Only what you see is affected, and only while you are here.");
        if (ImGui.Button("Join this visit"))
        {
            consent.JoinThisVisit();
        }

        ImGui.SameLine();
        if (ImGui.Button($"Always join {visit.TroupeName}"))
        {
            consent.AlwaysJoin();
        }

        if (ImGui.Button("Not now"))
        {
            consent.Leave();
        }

        ImGui.SameLine();
        if (ImGui.Button($"Never for {visit.TroupeName}"))
        {
            consent.NeverJoin();
        }
    }

    private void DrawTheShow(Visit visit)
    {
        ImGui.TextWrapped(visit.IsOnThePremises
            ? $"You are at {Introduce(visit)}. Its hosts are changing what you see."
            : $"{Introduce(visit)} is in this ward. Its hosts change how its yard looks to you as you come near.");
        var whole = realiser.Editor.Current;
        var shown = realiser.Shown;
        foreach (var kind in Grants.Kinds.Where(kind => Grants.Uses(shown, kind)))
        {
            ImGui.BulletText(Describe(kind, shown));
        }

        if (consent.IsCutOff)
        {
            ImGui.BulletText("Nothing: the line to Lantern is down, so you see the real world until it returns.");
        }
        else if (shown.IsEmpty)
        {
            ImGui.BulletText("Nothing at the moment.");
        }

        var withheld = consent.WithheldFrom(whole);
        if (withheld.Count > 0)
        {
            ImGui.TextWrapped("Withheld by your own choices below:");
            foreach (var kind in withheld)
            {
                ImGui.BulletText(NameOf(kind));
            }
        }

        if (ImGui.Button("Leave"))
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

    private void DrawGrants()
    {
        ImGui.TextWrapped("What a troupe you have joined may change for you:");
        foreach (var kind in Grants.Kinds)
        {
            var allowed = consent.Book.Grants.Allows(kind);
            if (ImGui.Checkbox(NameOf(kind), ref allowed))
            {
                consent.Grant(kind, allowed);
            }
        }
    }

    private static string Describe(SceneKind kind, Scene scene) => kind switch
    {
        SceneKind.Furnishings => $"{NameOf(kind)}: {scene.Furnishings.Count}",
        SceneKind.Lights => $"{NameOf(kind)}: {scene.Lights.Count}",
        SceneKind.Effects => $"{NameOf(kind)}: {scene.Effects.Count}",
        _ => NameOf(kind),
    };
}
