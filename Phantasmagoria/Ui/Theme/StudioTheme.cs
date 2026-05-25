using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Phantasmagoria.Ui.Theme;

// Pushed before one of our windows begins and popped after it ends, so no other plugin's window is touched.
internal sealed class StudioTheme
{
    // A slider's value is written over its grab, so the grab is slim and lets the number show through.
    private const float SliderGrabOpacity = 0.45f;
    private const float SliderGrabOpacityWhileHeld = 0.65f;

    private static readonly (ImGuiCol Slot, Vector4 Colour)[] Colours =
    [
        (ImGuiCol.Text, Palette.Text),
        (ImGuiCol.TextDisabled, Palette.Muted),
        (ImGuiCol.WindowBg, Palette.Faded(Palette.Base, 0.97f)),
        (ImGuiCol.ChildBg, Palette.Clear),
        (ImGuiCol.PopupBg, Palette.Raised),
        (ImGuiCol.Border, Palette.Border),
        (ImGuiCol.BorderShadow, Palette.Clear),
        (ImGuiCol.FrameBg, Palette.Raised),
        (ImGuiCol.FrameBgHovered, Palette.Lifted),
        (ImGuiCol.FrameBgActive, Palette.Pressed),
        (ImGuiCol.TitleBg, Palette.Base),
        (ImGuiCol.TitleBgActive, Palette.Raised),
        (ImGuiCol.TitleBgCollapsed, Palette.Base),
        (ImGuiCol.MenuBarBg, Palette.Raised),
        (ImGuiCol.ScrollbarBg, Palette.Clear),
        (ImGuiCol.ScrollbarGrab, Palette.Border),
        (ImGuiCol.ScrollbarGrabHovered, Palette.Pressed),
        (ImGuiCol.ScrollbarGrabActive, Palette.Muted),
        (ImGuiCol.CheckMark, Palette.Accent),
        (ImGuiCol.SliderGrab, Palette.Faded(Palette.Accent, SliderGrabOpacity)),
        (ImGuiCol.SliderGrabActive, Palette.Faded(Palette.Accent, SliderGrabOpacityWhileHeld)),
        (ImGuiCol.Button, Palette.Lifted),
        (ImGuiCol.ButtonHovered, Palette.Pressed),
        (ImGuiCol.ButtonActive, Palette.Faded(Palette.Accent, 0.45f)),
        (ImGuiCol.Header, Palette.Faded(Palette.Accent, 0.22f)),
        (ImGuiCol.HeaderHovered, Palette.Faded(Palette.Accent, 0.32f)),
        (ImGuiCol.HeaderActive, Palette.Faded(Palette.Accent, 0.45f)),
        (ImGuiCol.Separator, Palette.Border),
        (ImGuiCol.SeparatorHovered, Palette.Faded(Palette.Accent, 0.6f)),
        (ImGuiCol.SeparatorActive, Palette.Accent),
        (ImGuiCol.ResizeGrip, Palette.Border),
        (ImGuiCol.ResizeGripHovered, Palette.Faded(Palette.Accent, 0.6f)),
        (ImGuiCol.ResizeGripActive, Palette.Accent),
        (ImGuiCol.Tab, Palette.Raised),
        (ImGuiCol.TabHovered, Palette.Faded(Palette.Accent, 0.4f)),
        (ImGuiCol.TabActive, Palette.Faded(Palette.Accent, 0.28f)),
        (ImGuiCol.TabUnfocused, Palette.Raised),
        (ImGuiCol.TabUnfocusedActive, Palette.Faded(Palette.Accent, 0.2f)),
        (ImGuiCol.TableHeaderBg, Palette.Raised),
        (ImGuiCol.TableBorderStrong, Palette.Border),
        (ImGuiCol.TableBorderLight, Palette.Border),
        (ImGuiCol.TableRowBg, Palette.Clear),
        (ImGuiCol.TableRowBgAlt, Palette.Faded(Palette.Raised, 0.6f)),
        (ImGuiCol.TextSelectedBg, Palette.Faded(Palette.Accent, 0.4f)),
        (ImGuiCol.DragDropTarget, Palette.Accent),
        (ImGuiCol.NavHighlight, Palette.Accent),
        (ImGuiCol.ModalWindowDimBg, Palette.Faded(Palette.Base, 0.6f)),
    ];

    private static readonly (ImGuiStyleVar Slot, float Value)[] Measures =
    [
        (ImGuiStyleVar.WindowRounding, 6f),
        (ImGuiStyleVar.ChildRounding, 4f),
        (ImGuiStyleVar.FrameRounding, 4f),
        (ImGuiStyleVar.PopupRounding, 4f),
        (ImGuiStyleVar.GrabRounding, 3f),
        (ImGuiStyleVar.GrabMinSize, 8f),
        (ImGuiStyleVar.TabRounding, 4f),
        (ImGuiStyleVar.ScrollbarRounding, 6f),
        (ImGuiStyleVar.ScrollbarSize, 12f),
        (ImGuiStyleVar.WindowBorderSize, 1f),
        (ImGuiStyleVar.ChildBorderSize, 1f),
        (ImGuiStyleVar.FrameBorderSize, 0f),
    ];

    private static readonly (ImGuiStyleVar Slot, Vector2 Value)[] Spacings =
    [
        (ImGuiStyleVar.WindowPadding, new Vector2(10f, 10f)),
        (ImGuiStyleVar.FramePadding, new Vector2(7f, 4f)),
        (ImGuiStyleVar.ItemSpacing, new Vector2(8f, 6f)),
        (ImGuiStyleVar.ItemInnerSpacing, new Vector2(6f, 4f)),
        (ImGuiStyleVar.CellPadding, new Vector2(6f, 3f)),
    ];

    private bool isWorn;

    public void PutOn()
    {
        if (isWorn)
        {
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        foreach (var (slot, colour) in Colours)
        {
            ImGui.PushStyleColor(slot, colour);
        }

        foreach (var (slot, value) in Measures)
        {
            ImGui.PushStyleVar(slot, value * scale);
        }

        foreach (var (slot, value) in Spacings)
        {
            ImGui.PushStyleVar(slot, value * scale);
        }

        isWorn = true;
    }

    public void TakeOff()
    {
        if (!isWorn)
        {
            return;
        }

        ImGui.PopStyleVar(Measures.Length + Spacings.Length);
        ImGui.PopStyleColor(Colours.Length);
        isWorn = false;
    }
}
