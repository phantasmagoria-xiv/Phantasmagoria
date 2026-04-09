using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// The bar between two panes. Each gives how far it was dragged this frame.
internal static class Divider
{
    public static float Thickness => MathF.Round(6f * Kit.Scale);

    public static float BetweenColumns(string id, float height)
    {
        ImGui.InvisibleButton(id, new Vector2(Thickness, MathF.Max(height, 1f)));
        return Dragged(ImGuiMouseCursor.ResizeEw, vertical: true).X;
    }

    public static float BetweenRows(string id, float width)
    {
        ImGui.InvisibleButton(id, new Vector2(MathF.Max(width, 1f), Thickness));
        return Dragged(ImGuiMouseCursor.ResizeNs, vertical: false).Y;
    }

    private static Vector2 Dragged(ImGuiMouseCursor cursor, bool vertical)
    {
        var (held, hovered) = (ImGui.IsItemActive(), ImGui.IsItemHovered());
        if (held || hovered)
        {
            ImGui.SetMouseCursor(cursor);
        }

        var (from, to) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var middle = (from + to) / 2f;
        var colour = Palette.Packed(held ? Palette.Accent : hovered ? Palette.Faded(Palette.Accent, 0.6f) : Palette.Border);
        var canvas = ImGui.GetWindowDrawList();
        if (vertical)
        {
            canvas.AddLine(new Vector2(middle.X, from.Y), new Vector2(middle.X, to.Y), colour, MathF.Max(1f, Kit.Scale));
        }
        else
        {
            canvas.AddLine(new Vector2(from.X, middle.Y), new Vector2(to.X, middle.Y), colour, MathF.Max(1f, Kit.Scale));
        }

        return held ? ImGui.GetIO().MouseDelta : Vector2.Zero;
    }
}
