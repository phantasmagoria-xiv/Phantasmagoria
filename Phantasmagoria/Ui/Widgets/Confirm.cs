using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// A button for something that cannot be taken back with undo: it asks once, beside the button, before doing it.
internal static class Confirm
{
    private const string Question = "confirm";

    public static bool IconButton(FontAwesomeIcon icon, string tip, string question, string yes, string? whyNot = null)
    {
        using var id = ImRaii.PushId(tip);
        if (Kit.IconButton(icon, tip, whyNot, colour: whyNot is null ? Palette.Bad : null))
        {
            ImGui.OpenPopup(Question);
        }

        return Asked(Question, question, yes);
    }

    public static bool Button(string label, string question, string yes, string? tip = null, string? whyNot = null)
    {
        using var id = ImRaii.PushId(label);
        if (Kit.Button(label, tip, whyNot, whyNot is null ? Palette.Bad : null))
        {
            ImGui.OpenPopup(Question);
        }

        return Asked(Question, question, yes);
    }

    // The same question for something that is not a button, such as a menu entry: open the popup of this name, and draw this every frame beside where it was opened.
    public static bool Asked(string popupName, string question, string yes)
    {
        using var popup = ImRaii.Popup(popupName);
        if (!popup)
        {
            return false;
        }

        ImGui.PushTextWrapPos(Kit.Scaled(320f));
        ImGui.TextUnformatted(question);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        var confirmed = false;
        using (ImRaii.PushColor(ImGuiCol.Button, Palette.Faded(Palette.Bad, 0.35f)))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Palette.Faded(Palette.Bad, 0.55f)))
        {
            if (ImGui.Button(yes))
            {
                confirmed = true;
                ImGui.CloseCurrentPopup();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Keep as it is"))
        {
            ImGui.CloseCurrentPopup();
        }

        return confirmed;
    }
}
