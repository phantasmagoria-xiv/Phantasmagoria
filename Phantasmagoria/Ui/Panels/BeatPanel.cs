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
        var limiter = club.Limiter;
        var working = limiter.IsSmoothing || limiter.LightsHeldBack > 0;
        Kit.Icon(FontAwesomeIcon.ShieldAlt, working ? Palette.Caution : Palette.Good);
        ImGui.SameLine();
        ImGui.TextColored(working ? Palette.Caution : Palette.Muted, $"Flash limiter, always on: {club.LimiterSays}");
        Kit.Tip("On every viewer's own computer, changes of brightness are watched and held to a rate that is safe to look at, whatever a scene asks for. This shows what it is doing on yours.");

        if (club.IsSoftenedHere)
        {
            Kit.Notice(
                FontAwesomeIcon.EyeSlash,
                "This scene uses strobes or hard-edged chases, and you have not allowed flashing, so you are seeing the softened version: strobes hold steady and hard edges fade. Guests who allow flashing see them as written, within the limiter. Your own choice is among your viewing choices in the playbill.",
                Palette.Caution);
        }
        else if (club.UsesFlashing)
        {
            Kit.Muted("This scene uses flashing, which you have allowed. Guests who have not see it softened.");
        }
    }

    private void DrawTempo()
    {
        var tempo = club.Tempo;
        DrawReadout(tempo);
        DrawBar(tempo);

        using var locked = ImRaii.Disabled(!club.CanEdit);
        var wide = ImGui.GetContentRegionAvail().X;
        using (ImRaii.PushColor(ImGuiCol.Button, Palette.Faded(Palette.Accent, 0.22f)))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Palette.Faded(Palette.Accent, 0.34f)))
        {
            if (ImGui.Button((club.Taps == 0 ? "Tap tempo" : club.Taps < TapTempo.FewestTaps ? $"Tap ({club.Taps})" : $"Tap ({club.Taps}): following") + "###tap", new Vector2(wide, ImGui.GetFrameHeight() * 2f)))
            {
                club.Tap();
            }
        }

        Kit.Tip($"Tap along with the music. The first tap is the downbeat, and from tap {TapTempo.FewestTaps} on the tempo follows your taps. A long pause starts a new count.");

        using (var grid = new PropertyGrid("tempo"))
        {
            if (grid.Shown)
            {
                DrawNumbers(tempo);
            }
        }

        var none = tempo is null ? "The stage keeps no beat yet." : null;
        if (Kit.Button("Downbeat now", "The bar starts on the beat now sounding.", none))
        {
            club.DownbeatNow();
        }

        ImGui.SameLine();
        if (Kit.Button("Clear", "The stage keeps no beat: everything counted on it runs at its own rate. Undo brings the beat back.", none))
        {
            club.Clear();
        }

        if (club.Taps > 0)
        {
            ImGui.SameLine();
            if (Kit.Button("Forget taps", "Start the count of taps again."))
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
            ? "Counted on Lantern's clock, so the beat falls at the same moment for everyone here."
            : "Counted on this computer's clock until the live line to Lantern is open.");
    }

    // A line sweeps across the bar and the beat now sounding glows and fades: nothing here blinks.
    private void DrawBar(Tempo? tempo)
    {
        var size = new Vector2(ImGui.GetContentRegionAvail().X, Kit.Scaled(18f));
        var corner = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var canvas = ImGui.GetWindowDrawList();
        var beats = tempo?.BeatsPerBar ?? Tempo.UsualBeatsPerBar;
        var gap = Kit.Scaled(3f);
        var cell = (size.X - gap * (beats - 1)) / beats;
        var phase = club.Phase;
        for (var beat = 0; beat < beats; beat++)
        {
            var near = corner + new Vector2(beat * (cell + gap), 0f);
            var far = near + new Vector2(cell, size.Y);
            var glow = phase is { } sounding && sounding.BeatInBar == beat ? MathF.Sin(sounding.WithinBeat * MathF.PI) : 0f;
            canvas.AddRectFilled(near, far, Palette.Packed(Palette.Raised), Kit.Scaled(3f));
            canvas.AddRectFilled(near, far, Palette.Packed(Palette.Faded(Palette.Accent, 0.06f + 0.22f * glow)), Kit.Scaled(3f));
            canvas.AddRect(near, far, Palette.Packed(beat == 0 && tempo is not null ? Palette.Faded(Palette.Accent, 0.7f) : Palette.Border), Kit.Scaled(3f));
        }

        if (phase is { } now)
        {
            var x = corner.X + (now.BeatInBar + now.WithinBeat) / beats * size.X;
            canvas.AddLine(new Vector2(x, corner.Y), new Vector2(x, corner.Y + size.Y), Palette.Packed(Palette.Text), MathF.Max(2f, Kit.Scaled(2f)));
        }
    }

    private void DrawNumbers(Tempo? tempo)
    {
        var bpm = tempo?.BeatsPerMinute ?? StartingBpm;
        PropertyGrid.Row("BPM", "Beats a minute. Typing a new speed keeps the bar starting where it last did.");
        var width = ImGui.GetContentRegionAvail().X - (Kit.ButtonWidth("/2") + Kit.ButtonWidth("x2") + ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.SetNextItemWidth(MathF.Max(width, Kit.Scaled(50f)));
        if (ImGui.DragFloat("##bpm", ref bpm, 0.1f, Tempo.Slowest, Tempo.Fastest, "%.1f"))
        {
            club.SetBpm(bpm, gesture: "bpm");
        }

        ImGui.SameLine();
        if (Kit.Button("/2", "Half the speed.", tempo is null ? "The stage keeps no beat yet." : null))
        {
            club.SetBpm(bpm / 2f);
        }

        ImGui.SameLine();
        if (Kit.Button("x2", "Twice the speed.", tempo is null ? "The stage keeps no beat yet." : null))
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
        Kit.MutedWrapped("A ring of coloured spots hung at one point, turning together once every two bars. Nothing in it flashes.");
        ImGui.SetNextItemWidth(-float.Epsilon);
        ImGui.SliderInt("##spots", ref spots, DiscoBall.FewestSpots, DiscoBall.MostSpots, "%d spots");

        var whyNot = club.WhyNotEdit;
        var player = bench.PlayerPosition;
        if (Kit.Button("Hang one above me", "A disco ball a little above your head.", whyNot ?? (player is null ? "Log in to a character first." : null)) && player is { } feet)
        {
            Hang(feet + Vector3.UnitY * AboveThePlayer);
        }

        var selected = bench.Scene.CentreOf(bench.Selection.All);
        if (Kit.Button("Hang one at the selection", "A disco ball at the middle of what is selected.", whyNot ?? (selected is null ? "Nothing is selected." : null)) && selected is { } middle)
        {
            Hang(middle);
        }
    }

    private void Hang(Vector3 centre)
    {
        var hung = club.StampDiscoBall(centre, spots);
        if (hung.Count == 0)
        {
            bench.Say($"Not added: a stage holds at most {SceneBudget.Lights} lights.", isBad: true);
            return;
        }

        bench.Selection.Select(hung);
        bench.Say($"Hung a disco ball of {hung.Count} spots, as the group {DiscoBall.Name}. Undo takes it down.");
    }
}
