using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Panels.Beat;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The stage's beat, and what keeps time with it: the animations of its lights and the motions of its items.
internal sealed class BeatPanel(Workbench bench, ClubKit club, AnimatorEditor animators, MotionEditor motions) : IStudioPanel
{
    private const float TempoWidth = 250f;
    private const float MotionWidth = 300f;
    private const float ReadoutScale = 2.6f;
    private const float StartingBpm = 120f;
    private const float AboveThePlayer = 3f;

    private readonly LimiterShield shield = new(club);
    private readonly BeatTools beat = new(club);
    private int spots = DiscoBall.UsualSpots;

    public string Title => "Beat";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Music;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        DrawSafety();
        if (club.WhyNotEdit is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.Lock, whyNot, Palette.Caution);
        }

        var available = ImGui.GetContentRegionAvail();
        if (available.X < Kit.Scaled(TempoWidth + MotionWidth + 260f))
        {
            DrawStacked();
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var (tempoWidth, motionWidth) = (Kit.Scaled(TempoWidth), Kit.Scaled(MotionWidth));
        using (var tempo = ImRaii.Child("tempo", new Vector2(tempoWidth, 0f), true))
        {
            if (tempo)
            {
                DrawTempo();
                ImGui.Spacing();
                DrawDiscoBall();
            }
        }

        ImGui.SameLine();
        using (var lights = ImRaii.Child("animator", new Vector2(available.X - tempoWidth - motionWidth - spacing * 2f, 0f), true))
        {
            if (lights)
            {
                Kit.Heading("Light animation");
                animators.Draw();
            }
        }

        ImGui.SameLine();
        using var moving = ImRaii.Child("motion", new Vector2(motionWidth, 0f), true);
        if (moving)
        {
            Kit.Heading("Motion");
            motions.Draw();
        }
    }

    private void DrawStacked()
    {
        using var all = ImRaii.Child("stacked", Vector2.Zero, false);
        if (!all)
        {
            return;
        }

        DrawTempo();
        if (ImGui.CollapsingHeader("Light animation", ImGuiTreeNodeFlags.DefaultOpen))
        {
            animators.Draw();
        }

        if (ImGui.CollapsingHeader("Motion", ImGuiTreeNodeFlags.DefaultOpen))
        {
            motions.Draw();
        }

        if (ImGui.CollapsingHeader("Disco ball"))
        {
            DrawDiscoBall();
        }
    }

    // The limiter is only ever reported here. Nothing in the studio switches it off.
    private void DrawSafety()
    {
        shield.Draw(inWords: true);

        if (club.IsSoftenedHere)
        {
            Kit.Notice(
                FontAwesomeIcon.EyeSlash,
                "This scene uses strobes or hard-edged chases. You haven't allowed flashing, so you see a softened version: strobes stay steady and hard edges fade. Guests who allow flashing see them as made, within the flash limiter. You can change your choice in the Playbill.",
                Palette.Caution);
        }
        else if (club.UsesFlashing)
        {
            Kit.Muted("This scene uses flashing, which you've allowed. Guests who haven't allowed it see it softened.");
        }
    }

    private void DrawTempo()
    {
        var tempo = club.Tempo;
        DrawReadout(tempo);
        beat.DrawBar(new Vector2(ImGui.GetContentRegionAvail().X, Kit.Scaled(18f)));

        using var locked = ImRaii.Disabled(!club.CanEdit);
        beat.DrawTap(new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() * 2f));

        using (var grid = new PropertyGrid("tempo"))
        {
            if (grid.Shown)
            {
                DrawNumbers(tempo);
            }
        }

        var none = tempo is null ? "No tempo set." : null;
        if (Kit.Button("Start bar", "Makes this beat the first of the bar.", none))
        {
            club.DownbeatNow();
        }

        ImGui.SameLine();
        if (Kit.Button("Clear", "Removes the tempo.", none))
        {
            club.Clear();
        }

        if (club.Taps > 0)
        {
            ImGui.SameLine();
            if (Kit.Button("Reset taps"))
            {
                club.ForgetTaps();
            }
        }
    }

    private void DrawReadout(Tempo? tempo)
    {
        ImGui.SetWindowFontScale(ReadoutScale);
        ImGui.TextColored(tempo is null ? Palette.Muted : Palette.Text, tempo is null ? "--" : $"{tempo.BeatsPerMinute:0.0}");
        ImGui.SetWindowFontScale(1f);
        ImGui.SameLine();
        using var beside = ImRaii.Group();
        Kit.Muted("BPM");
        if (club.Phase is { } phase)
        {
            Kit.Muted($"bar {phase.Bar + 1} · beat {phase.BeatInBar + 1}");
        }

        Kit.Tip(club.BeatIsShared
            ? "Lantern's clock: the beat lands together for everyone."
            : "This computer's clock, until Lantern connects.");
    }

    private void DrawNumbers(Tempo? tempo)
    {
        var bpm = tempo?.BeatsPerMinute ?? StartingBpm;
        PropertyGrid.Row("BPM", "Beats per minute.");
        var width = ImGui.GetContentRegionAvail().X - (Kit.ButtonWidth("/2") + Kit.ButtonWidth("x2") + ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.SetNextItemWidth(MathF.Max(width, Kit.Scaled(50f)));
        if (ImGui.DragFloat("##bpm", ref bpm, 0.1f, Tempo.Slowest, Tempo.Fastest, "%.1f"))
        {
            club.SetBpm(bpm, gesture: "bpm");
        }

        ImGui.SameLine();
        if (Kit.Button("/2", "Half speed.", tempo is null ? "No tempo set." : null))
        {
            club.SetBpm(bpm / 2f);
        }

        ImGui.SameLine();
        if (Kit.Button("x2", "Double speed.", tempo is null ? "No tempo set." : null))
        {
            club.SetBpm(bpm * 2f);
        }

        var beatsPerBar = tempo?.BeatsPerBar ?? Tempo.UsualBeatsPerBar;
        PropertyGrid.Row("Beats in a bar");
        if (ImGui.SliderInt("##bar", ref beatsPerBar, 1, Tempo.MostBeatsPerBar))
        {
            club.SetBpm(bpm, beatsPerBar, "beats in a bar");
        }
    }

    private void DrawDiscoBall()
    {
        Kit.Heading(DiscoBall.Name);
        Kit.MutedWrapped("A ring of coloured spots, turning once every two bars. No flashing.");
        ImGui.SetNextItemWidth(-float.Epsilon);
        ImGui.SliderInt("##spots", ref spots, DiscoBall.FewestSpots, DiscoBall.MostSpots, "%d spots");

        var whyNot = club.WhyNotEdit;
        var player = bench.PlayerPosition;
        if (Kit.Button("Add above me", "Just above your head.", whyNot ?? (player is null ? "Log in to a character first." : null)) && player is { } feet)
        {
            Hang(feet + Vector3.UnitY * AboveThePlayer);
        }

        var selected = bench.Scene.CentreOf(bench.Selection.All);
        if (Kit.Button("Add at selection", "At the middle of the selection.", whyNot ?? (selected is null ? "Nothing selected." : null)) && selected is { } middle)
        {
            Hang(middle);
        }
    }

    private void Hang(Vector3 centre)
    {
        var hung = club.StampDiscoBall(centre, spots);
        if (hung.Count == 0)
        {
            bench.Say($"Not added: a scene holds at most {SceneBudget.Lights} lights.", isBad: true);
            return;
        }

        bench.Selection.Select(hung);
        bench.Say($"Added a disco ball ({hung.Count} spots), group {DiscoBall.Name}.");
    }
}
