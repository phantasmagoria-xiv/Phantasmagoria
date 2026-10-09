using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells;

// The Studio with no window round it. A preview: three capsules along the top of the game's view, a dock and a status
// line along the bottom, and for now each panel of the workspace lent a window of its own.
internal sealed class WorldShell(Workbench bench, PanelHost host, Capsules capsules, Dock dock, StatusLine status) : IStudioShell
{
    private const float Margin = 8f;

    private readonly Piece[] pieces = [.. capsules.Pieces, .. dock.Pieces, .. status.Pieces];

    public Shell Kind => Shell.World;

    public bool HasFocus => host.AFloatingPanelHasFocus || pieces.Any(piece => piece.WasDrawnLately && piece.HasFocus);

    public bool IsEngaged => true;

    public Vector2? Centre => null;

    public bool WasDrawnThisFrame => capsules.HoldsTheCommandBox;

    // A panel the workspace shows and the player has not floated. One no workspace names stands in Build, as in the window.
    // With no stage to work on, the notice in the dock's place says so once and no panel is shown to say it again.
    public bool Lends(IStudioPanel panel)
    {
        var layout = bench.Layouts.Layout;
        return bench.Stage is not null
            && !bench.IsClosed
            && !layout.IsFloating(panel.Title)
            && (layout.Arrangement.SlotOf(panel.Title) is not null
                || (layout.Workspace == Workspace.Build && !host.IsHeld(panel) && Workspaces.NearestShowing(panel.Title, Workspace.Build) is null));
    }

    public void Draw()
    {
        var screen = ImGui.GetMainViewport();
        var (corner, size, margin) = (screen.WorkPos, screen.WorkSize, Kit.Scaled(Margin));
        capsules.Draw(corner, size, margin);
        dock.Draw(corner + new Vector2(size.X / 2f, size.Y - margin), size.X - margin * 2f);
        status.Draw(corner + size - new Vector2(margin, margin), dock.Rect, margin);

        // Placing never places through a piece.
        foreach (var piece in pieces)
        {
            if (piece.WasDrawnThisFrame)
            {
                bench.Placement.KeepClearOf(piece.Rect);
            }
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            bench.Layouts.PersistChanges();
        }
    }

    public void Show(string panel) => host.BringForward(panel);
}
