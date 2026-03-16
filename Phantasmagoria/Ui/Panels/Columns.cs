using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// A browser is a list beside its options while there is width for both, and the list above its options when there is not.
internal static class Columns
{
    public static bool IsWide => ImGui.GetContentRegionAvail().X >= Kit.Scaled(520f);

    public static float SideWidth => MathF.Min(Kit.Scaled(300f), ImGui.GetContentRegionAvail().X * 0.45f);

    public static Vector2 ListSize(bool wide)
    {
        var available = ImGui.GetContentRegionAvail();
        return wide
            ? new Vector2(MathF.Max(available.X - SideWidth - ImGui.GetStyle().ItemSpacing.X, 1f), MathF.Max(available.Y, 1f))
            : new Vector2(0f, MathF.Max(available.Y * 0.5f, Kit.Scaled(140f)));
    }
}
