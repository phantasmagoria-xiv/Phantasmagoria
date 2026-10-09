using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells;

// The Studio with no window round it. A preview, and as plain as can be for now: one capsule at the top of the game's
// view, and each panel of the workspace lent a window of its own.
internal sealed class WorldShell(Workbench bench, PanelHost host, WorkspaceSwitch workspaceSwitch, WaysOut waysOut, CommandBox commandBox) : IStudioShell
{
    private const float Margin = 8f;

    private readonly Piece capsule = new("capsule");

    public Shell Kind => Shell.World;

    public bool IsEngaged => capsule.HasFocus || host.AFloatingPanelHasFocus;

    public Vector2? Centre => null;

    public bool WasDrawnThisFrame => capsule.WasDrawnThisFrame;

    // A panel the workspace shows and the player has not floated. One no workspace names stands in Build, as in the window.
    public bool Lends(IStudioPanel panel)
    {
        var layout = bench.Layouts.Layout;
        return !layout.IsFloating(panel.Title)
            && (layout.Arrangement.SlotOf(panel.Title) is not null
                || (layout.Workspace == Workspace.Build && !host.IsHeld(panel) && Workspaces.NearestShowing(panel.Title, Workspace.Build) is null));
    }

    public void Draw()
    {
        var screen = ImGui.GetMainViewport();
        using (var shown = capsule.Begin(screen.WorkPos + new Vector2(screen.WorkSize.X / 2f, Kit.Scaled(Margin)), new Vector2(0.5f, 0f)))
        {
            if (shown)
            {
                DrawCapsule();
            }
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            bench.Layouts.PersistChanges();
        }
    }

    public void Show(string panel) => host.BringForward(panel);

    private void DrawCapsule()
    {
        workspaceSwitch.Draw();
        ImGui.SameLine();
        commandBox.Draw(withLabel: false, withinTheScreen: true);
        ImGui.SameLine();
        waysOut.DrawRealWorld(withLabel: true);
        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.WindowMaximize, Shortcuts.WithShortcut("Use the classic window", StudioCommand.SwapLayout)))
        {
            bench.SwapLayout();
        }
    }
}
