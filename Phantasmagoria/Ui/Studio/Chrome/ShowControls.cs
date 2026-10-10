using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// The controls that bring the whole stage back while a show runs: Stop all, the blackout, and Reset to base.
internal sealed class ShowControls(ShowMaster master)
{
    private string BlackoutLabel => master.IsDark ? "Lights on" : "Blackout";

    private FontAwesomeIcon BlackoutIcon => master.IsDark ? FontAwesomeIcon.Sun : FontAwesomeIcon.Moon;

    private Vector4 BlackoutFill => Palette.Faded(master.IsDark ? Palette.Caution : Palette.Bad, 0.5f);

    public void Draw(ChromeRoom room)
    {
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Stop, "Stop all"));
        DrawStopAll(room.Roomy);
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, BlackoutLabel));
        if (Kit.IconTextOrIconButton(room.Roomy, BlackoutIcon, BlackoutLabel, ShowMaster.BlackoutTip(master.IsDark), master.WhyNoBlackout, fill: BlackoutFill))
        {
            master.BlackoutOrLightsUp();
        }

        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base"));
        DrawReset(room.Roomy);
    }

    public void DrawStopAll(bool roomy)
    {
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Stop, "Stop all", "Stop every cue now. The scene snaps back to base.", master.WhyNotRelease, colour: Palette.Base, fill: Palette.Bad))
        {
            master.StopAll();
        }
    }

    public void DrawReset(bool roomy)
    {
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.History, "Reset to base", $"Stop every cue and fade back to base over {master.FadeSeconds:0.0} s (set on the cue pad).", master.WhyNotRelease))
        {
            master.ResetToBase();
        }
    }

    // The blackout as the console has it: set apart and as large as the size given, its icon above its word.
    public void DrawBlackout(Vector2 size)
    {
        var whyNot = master.WhyNoBlackout;
        var corner = ImGui.GetCursorScreenPos();
        bool pressed;
        using (ImRaii.Disabled(whyNot is not null))
        using (ImRaii.PushColor(ImGuiCol.Button, BlackoutFill))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Palette.Faded(BlackoutFill, 0.85f)))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, Palette.Faded(BlackoutFill, 0.7f)))
        {
            pressed = ImGui.Button("##blackout", size);
        }

        var ink = Palette.Packed(whyNot is null ? Palette.Text : Palette.Faded(Palette.Text, 0.45f));
        var canvas = ImGui.GetWindowDrawList();
        var label = BlackoutLabel;
        var words = ImGui.CalcTextSize(label);
        var fits = words.X + ImGui.GetStyle().FramePadding.X * 2f <= size.X;
        var height = ImGui.GetFontSize() + (fits ? ImGui.GetFontSize() + ImGui.GetStyle().ItemInnerSpacing.Y : 0f);
        var top = corner.Y + (size.Y - height) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            var icon = BlackoutIcon.ToIconString();
            canvas.AddText(new Vector2(corner.X + (size.X - ImGui.CalcTextSize(icon).X) / 2f, top), ink, icon);
        }

        if (fits)
        {
            canvas.AddText(new Vector2(corner.X + (size.X - words.X) / 2f, top + height - ImGui.GetFontSize()), ink, label);
        }

        var tip = ShowMaster.BlackoutTip(master.IsDark);
        Kit.Tip(whyNot is null ? (fits ? tip : $"{label}\n{tip}") : $"{label}\n{tip}\n{whyNot}");
        if (pressed && whyNot is null)
        {
            master.BlackoutOrLightsUp();
        }
    }
}
