using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells;

// The Studio with no window round it. A preview: three capsules along the top of the game's view, a dock and a status
// line along the bottom, and at each side a rail whose icons open the workspace's panels as drawers. Perform is its
// console and the capsules, and nothing else.
internal sealed class WorldShell(Workbench bench, PanelHost host, Capsules capsules, Dock dock, ShowConsole console, StatusLine status, Drawers drawers, Rail[] rails) : IStudioShell
{
    private const float Margin = 8f;

    private readonly Piece[] pieces = [.. capsules.Pieces, .. dock.Pieces, .. console.Pieces, .. status.Pieces, .. rails.SelectMany(rail => rail.Pieces)];
    private bool wasArmed;

    public Shell Kind => Shell.World;

    public bool HasFocus => host.AFloatingPanelHasFocus || pieces.Any(piece => piece.WasDrawnLately && piece.HasFocus);

    public bool IsEngaged => true;

    public Vector2? Centre => null;

    public bool WasDrawnThisFrame => capsules.HoldsTheCommandBox;

    public ShellHandover Handover => drawers.Handover;

    public bool ADrawerWouldClose => drawers.WouldLetGo(Pins);

    private WorldShellLayout Pins => bench.Layouts.Layout.InTheWorld;

    public void Take(ShellHandover handover) => drawers.Take(handover, Pins);

    public void LetGoOfDrawers() => drawers.LetGo(Pins);

    public void Draw()
    {
        var screen = ImGui.GetMainViewport();
        var (corner, size, margin) = (screen.WorkPos, screen.WorkSize, Kit.Scaled(Margin));
        capsules.Draw(corner, size, margin);

        // The console stands at the bottom, and where it shares a workspace with the dock, the dock stands on it.
        var foot = corner + new Vector2(size.X / 2f, size.Y - margin);
        console.Draw(foot, size - new Vector2(margin * 2f, 0f));
        dock.Draw(console.IsUp ? foot with { Y = console.Rect.Min.Y - margin } : foot, size.X - margin * 2f);
        (Vector2 Min, Vector2 Max) lowest = dock.IsShown ? dock.Rect : console.IsUp ? console.Rect : (foot, foot);
        status.Draw(corner + size - new Vector2(margin, margin), lowest, margin);
        DrawRails(corner, size, margin, lowest.Min.Y);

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

    // The host asks for the panel in front, and its rail answers by opening its drawer.
    public void Show(string panel) => host.BringForward(panel);

    // With no stage to work on, the notice in the dock's place says so once and no panel is shown to say it again.
    private void DrawRails(Vector2 corner, Vector2 size, float margin, float lowest)
    {
        if (bench.Stage is null || bench.IsClosed)
        {
            return;
        }

        var isArmed = bench.Placement.IsArmed;
        if (isArmed && !wasArmed)
        {
            LetGoOfDrawers();
        }

        wasArmed = isArmed;
        var top = capsules.Pieces.Max(piece => piece.Rect.Max.Y) + margin;
        var bottom = MathF.Min(lowest, status.Top) - margin;
        foreach (var rail in rails)
        {
            rail.Draw(corner, size, margin, top, bottom);
        }
    }
}
