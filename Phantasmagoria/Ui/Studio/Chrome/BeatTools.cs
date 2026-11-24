using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// The beat where it is watched and tapped: the lights of the bar, the tap button, and the tempo in a line.
internal sealed class BeatTools(ClubKit club)
{
    // With less motion the beat now sounding is lit and does not glow.
    public Func<bool> LessMotion { get; init; } = () => false;

    // The tempo in one line, for where there is no room for the Beat panel's large figures.
    public void DrawTempo()
    {
        var tempo = club.Tempo;
        ImGui.TextColored(tempo is null ? Palette.Muted : Palette.Text, tempo is null ? "-- BPM" : $"{tempo.BeatsPerMinute:0.0} BPM");
        Kit.Tip(tempo is null
            ? "No tempo yet. Tap along, or set one in the Beat panel."
            : club.Phase is { } phase ? $"Bar {phase.Bar + 1}, beat {phase.BeatInBar + 1}" : null);
    }

    // A line sweeps across the bar and the beat now sounding glows and fades: nothing here blinks.
    public void DrawBar(Vector2 size)
    {
        var tempo = club.Tempo;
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
            var glow = phase is not { } sounding || sounding.BeatInBar != beat ? 0f : LessMotion() ? 1f : MathF.Sin(sounding.WithinBeat * MathF.PI);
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

    public void DrawTap(Vector2 size, bool brief = false)
    {
        using (ImRaii.Disabled(!club.CanEdit))
        using (ImRaii.PushColor(ImGuiCol.Button, Palette.Faded(Palette.Accent, 0.22f)))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Palette.Faded(Palette.Accent, 0.34f)))
        {
            var label = club.Taps == 0 ? (brief ? "Tap" : "Tap tempo")
                : club.Taps < TapTempo.FewestTaps || brief ? $"Tap ({club.Taps})"
                : $"Tap ({club.Taps}): following";
            if (ImGui.Button($"{label}###tap", size))
            {
                club.Tap();
            }
        }

        var how = $"Tap along. The first tap is beat one. From tap {TapTempo.FewestTaps} the tempo follows. A long pause restarts.";
        Kit.Tip(club.WhyNotEdit is { } whyNot ? $"{how}\n{whyNot}" : how);
    }
}
