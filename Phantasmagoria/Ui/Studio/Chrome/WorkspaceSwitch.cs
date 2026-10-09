using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Build, Light, Perform: a pill for each, the one in use lit.
internal sealed class WorkspaceSwitch(Workbench bench)
{
    public static float Gap => ImGui.GetStyle().ItemSpacing.X * 0.5f;

    public static float Width => Workspaces.All.Sum(arrangement => Kit.PillWidth(arrangement.Name)) + Gap * (Workspaces.All.Count - 1);

    public void Draw()
    {
        var current = bench.Workspace;
        foreach (var arrangement in Workspaces.All)
        {
            if (arrangement.Workspace != Workspace.Build)
            {
                ImGui.SameLine(0f, Gap);
            }

            var isOn = arrangement.Workspace == current;
            var tip = $"{arrangement.Purpose} ({Shortcuts.LabelOf(Shortcuts.For(arrangement.Workspace))})";
            if (Kit.Pill(arrangement.Name, isOn ? Palette.Text : Palette.Muted, isOn ? Palette.Faded(Palette.Accent, 0.35f) : Palette.Lifted, tip))
            {
                bench.Show(arrangement.Workspace);
            }
        }
    }
}
