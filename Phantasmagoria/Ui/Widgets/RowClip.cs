using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Phantasmagoria.Ui.Widgets;

// Draws only the rows of a long list that are in view. Every row must be one line of exactly the given height.
internal static class RowClip
{
    public static void Draw(int count, float rowHeight, Action<int> drawRow)
    {
        var pitch = rowHeight + ImGui.GetStyle().ItemSpacing.Y;
        var top = ImGui.GetCursorPosY();
        var scrolledPast = ImGui.GetScrollY() - top;
        var first = Math.Clamp((int)MathF.Floor(scrolledPast / pitch), 0, count);
        var last = Math.Clamp((int)MathF.Ceiling((scrolledPast + ImGui.GetWindowHeight()) / pitch), first, count);
        for (var index = first; index < last; index++)
        {
            ImGui.SetCursorPosY(top + index * pitch);
            drawRow(index);
        }

        ImGui.SetCursorPosY(top + count * pitch);
        ImGui.Dummy(Vector2.Zero);
    }
}
