using Dalamud.Bindings.ImGui;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// Two columns, a name and its control, so every property in a panel lines up.
internal readonly ref struct PropertyGrid
{
    private readonly bool shown;

    public PropertyGrid(string id)
    {
        shown = ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings);
        if (shown)
        {
            ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthFixed, MathF.Min(Kit.Scaled(120f), ImGui.GetContentRegionAvail().X * 0.32f));
            ImGui.TableSetupColumn("control", ImGuiTableColumnFlags.WidthStretch);
        }
    }

    public bool Shown => shown;

    public void Dispose()
    {
        if (shown)
        {
            ImGui.EndTable();
        }
    }

    // Starts a row: the name goes in the first column, wrapping when it is longer than the column, and the next control
    // fills the second.
    public static void Row(string name, string? tip = null)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(Palette.Muted, name);
        ImGui.PopTextWrapPos();

        Kit.Tip(tip);
        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-float.Epsilon);
    }
}
