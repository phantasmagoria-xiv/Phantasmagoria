using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// The eight things most often done to an item, in a wheel under the pointer where it was right-clicked. A click on a
// wedge does what its button on the card does, and closes the wheel. A click anywhere else, or Esc, closes it and does nothing.
internal sealed class ActionWheel(Workbench bench, ItemActions actions)
{
    private const ImGuiWindowFlags Chrome = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking;

    private Vector2 centre;
    private int openedFor = -1;
    private int aliveInFrame = -2;
    private int closedByEscapeInFrame = -2;
    private bool isOpen;
    private bool aButtonWasDown;
    private bool escapeWasDown;

    // A wheel no longer drawn, because the workspace or the layout changed under it, is closed.
    public bool IsOpen => isOpen && ImGui.GetFrameCount() - aliveInFrame <= 1;

    // Esc that closed the wheel does nothing more that frame.
    public bool HoldsEscape => IsOpen || ImGui.GetFrameCount() - closedByEscapeInFrame <= 1;

    public void Open(Vector2 at)
    {
        var screen = ImGuiHelpers.MainViewport;
        centre = Wheel.Held(at, Kit.Scaled(Wheel.Rim), ScreenBox.At(screen.Pos, screen.Size));
        (isOpen, openedFor, aliveInFrame, aButtonWasDown, escapeWasDown) = (true, bench.Selection.Changes, ImGui.GetFrameCount(), true, true);
    }

    // Every frame World-first could show it. It closes with what it was opened for.
    public void Draw()
    {
        var selection = bench.Selection;
        if (!IsOpen || selection.All.Count == 0 || selection.Changes != openedFor || bench.Placement.IsArmed)
        {
            isOpen = false;
            return;
        }

        aliveInFrame = ImGui.GetFrameCount();
        var escapeIsDown = SystemKeys.IsDown(SystemKeys.Escape);
        if (escapeIsDown && !escapeWasDown)
        {
            (isOpen, closedByEscapeInFrame) = (false, ImGui.GetFrameCount());
            return;
        }

        escapeWasDown = escapeIsDown;
        var (hub, rim) = (Kit.Scaled(Wheel.Hub), Kit.Scaled(Wheel.Rim));
        var side = new Vector2(rim * 2f);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(centre - new Vector2(rim));
        ImGui.SetNextWindowSize(side);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.Begin("##phantasmagoria-wheel", Chrome);
        ImGui.PopStyleVar();
        if (shown)
        {
            ImGui.InvisibleButton("wheel", side);
            var isOver = ImGui.IsWindowHovered();
            var row = actions.RoundTheWheel();
            var under = isOver ? Wheel.WedgeAt(ImGui.GetMousePos() - centre, hub, rim) : null;
            DrawWedges(row, under, hub, rim);

            // A press anywhere closes it. One on a wedge that can be used does that first.
            var aButtonIsDown = SystemKeys.IsDown(SystemKeys.LeftMouseButton) || SystemKeys.IsDown(SystemKeys.RightMouseButton);
            if (aButtonIsDown && !aButtonWasDown)
            {
                isOpen = false;
                if (under is { } wedge && row[wedge].WhyNot is null && SystemKeys.IsDown(SystemKeys.LeftMouseButton))
                {
                    row[wedge].Run();
                }
            }

            aButtonWasDown = aButtonIsDown;
        }

        ImGui.End();
    }

    // Each wedge is its icon. The one under the pointer is lit and named in the hub. Delete is red, and says so in words.
    private static void DrawWedges(IReadOnlyList<ItemAction> row, int? under, float hub, float rim)
    {
        var canvas = ImGui.GetWindowDrawList();
        var at = ImGui.GetWindowPos() + new Vector2(rim);
        var (middle, thickness, gap) = ((hub + rim) / 2f, rim - hub - Kit.Scaled(4f), Kit.Scaled(2.5f) / ((hub + rim) / 2f));
        canvas.AddCircleFilled(at, rim, Palette.Packed(Palette.Faded(Palette.Base, 0.92f)), 64);
        for (var wedge = 0; wedge < row.Count; wedge++)
        {
            var action = row[wedge];
            var (isUnder, canRun) = (under == wedge, action.WhyNot is null);
            var fill = isUnder && canRun
                ? Palette.Faded(action.IsDelete ? Palette.Bad : Palette.Accent, 0.4f)
                : action.IsLit ? Palette.Faded(Palette.Accent, 0.22f) : Palette.Lifted;
            canvas.PathArcTo(at, middle, Wheel.MiddleOf(wedge) - Wheel.HalfAWedge + gap, Wheel.MiddleOf(wedge) + Wheel.HalfAWedge - gap, 12);
            canvas.PathStroke(Palette.Packed(fill), ImDrawFlags.None, thickness);

            var ink = !canRun ? Palette.Muted : action.IsDelete ? Palette.Bad : action.IsLit ? Palette.Accent : Palette.Text;
            ImGui.PushFont(UiBuilder.IconFont);
            var icon = action.Icon.ToIconString();
            canvas.AddText(at + Wheel.At(wedge, middle) - ImGui.CalcTextSize(icon) / 2f, Palette.Packed(ink), icon);
            ImGui.PopFont();
        }

        if (under is { } named)
        {
            var name = row[named].Name;
            canvas.AddText(at - ImGui.CalcTextSize(name) / 2f, Palette.Packed(row[named].WhyNot is null ? Palette.Text : Palette.Muted), name);
            ImGui.SetTooltip(row[named].WhyNot is { } whyNot ? $"{row[named].Tip}\n{whyNot}" : row[named].Tip);
        }
    }
}
