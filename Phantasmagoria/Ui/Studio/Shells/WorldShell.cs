using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells;

// The Studio with no window round it. A preview: three capsules along the top of the game's view, a dock and a status
// line along the bottom, and at each side a rail whose icons open the workspace's panels as drawers. Perform is its
// console and the capsules, and nothing else.
internal sealed class WorldShell(Workbench bench, PanelHost host, Slots slots, Capsules capsules, Dock dock, ShowConsole console, StatusLine status, Drawers drawers, Rail[] rails, SelectionCard card, CommandBox commandBox) : IStudioShell
{
    private readonly Piece focus = new("focus", slots, EdgeSlot.Top, inTheWay: false, fade: FadeKind.Never);

    private const float Margin = 8f;

    // Drawers come and go, so the pieces are gathered afresh.
    private IEnumerable<Piece> pieces => [.. capsules.Pieces, .. dock.Pieces, .. console.Pieces, .. status.Pieces, .. rails.SelectMany(rail => rail.Pieces), .. card.Pieces, focus];

    public Shell Kind => Shell.World;

    public bool HasFocus => host.AFloatingPanelHasFocus || pieces.Any(piece => piece.WasDrawnLately && piece.HasFocus);

    public bool IsEngaged => true;

    public Vector2? Centre => null;

    public bool WasDrawnThisFrame => capsules.HoldsTheCommandBox || focus.WasDrawnThisFrame;

    public ShellHandover Handover => drawers.Handover;

    public bool ADrawerWouldClose => drawers.WouldLetGo(Pins);

    private WorldShellLayout Pins => bench.Layouts.Layout.InTheWorld;

    public void Take(ShellHandover handover) => drawers.Take(handover, Pins);

    public void LetGoOfDrawers() => drawers.LetGo(Pins);

    public void Draw()
    {
        var screen = ImGui.GetMainViewport();
        var (corner, size, margin) = (screen.WorkPos, screen.WorkSize, Kit.Scaled(Margin));
        slots.Follow(corner, size);
        if (bench.IsFocused)
        {
            DrawFocus(corner + new Vector2(size.X / 2f, margin));
            return;
        }

        capsules.Draw(corner, size, margin);

        // The console stands at the bottom, and where it shares a workspace with the dock, the dock stands on it.
        // Either may have been dragged elsewhere, or have stepped aside: then nothing is laid out by it.
        var foot = corner + new Vector2(size.X / 2f, size.Y - margin);
        console.Draw(foot, size - new Vector2(margin * 2f, 0f));
        dock.Draw(console.IsUp && console.IsAtHome ? foot with { Y = console.Rect.Min.Y - margin } : foot, size.X - margin * 2f);
        (Vector2 Min, Vector2 Max) lowest = dock.IsShown ? dock.Rect : console.IsUp ? console.Rect : (foot, foot);
        var lowestIsAtHome = dock.IsShown ? dock.IsAtHome : !console.IsUp || console.IsAtHome;
        var isInTheLowerHalf = lowest.Min.Y > corner.Y + size.Y / 2f;
        status.Draw(corner + size - new Vector2(margin, margin), isInTheLowerHalf ? lowest : (foot, foot), lowestIsAtHome, margin);
        DrawRails(corner, size, margin);
        if (bench.Stage is not null && !bench.IsClosed && bench.Workspace != Workspace.Perform)
        {
            card.Draw(RoomBetween(corner, size, margin), [.. rails.SelectMany(rail => rail.Pieces).Where(piece => piece.WasDrawnThisFrame).Select(BoxOf)]);
        }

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

    // All that is left of the Studio in Focus: how to bring it back, and the command box, which still does anything.
    private void DrawFocus(Vector2 topMiddle)
    {
        using (var shown = focus.Begin(topMiddle, new Vector2(0.5f, 0f)))
        {
            if (shown)
            {
                commandBox.Draw(withLabel: false, withinTheScreen: true);
                ImGui.SameLine();
                if (Kit.Button($"Leave Focus ({Shortcuts.LabelOf(StudioCommand.Focus)})", "Controls hidden. The scene, cue keys and command box still work."))
                {
                    bench.FocusOrNot();
                }
            }
        }

        bench.Placement.KeepClearOf(focus.Rect);
    }

    // What is left of the game's view between the capsules and whatever stands along the bottom.
    private ScreenBox RoomBetween(Vector2 corner, Vector2 size, float margin)
    {
        var middle = corner.Y + size.Y / 2f;
        var (top, bottom) = (corner.Y, corner.Y + size.Y);
        foreach (var piece in capsules.Pieces.Concat(dock.Pieces).Concat(console.Pieces).Concat(status.Pieces))
        {
            if (!piece.WasDrawnThisFrame)
            {
                continue;
            }

            if (piece.Rect.Max.Y < middle)
            {
                top = MathF.Max(top, piece.Rect.Max.Y);
            }
            else if (piece.Rect.Min.Y > middle)
            {
                bottom = MathF.Min(bottom, piece.Rect.Min.Y);
            }
        }

        return new ScreenBox(new Vector2(corner.X + margin, top + margin), new Vector2(corner.X + size.X - margin, bottom - margin));
    }

    private static ScreenBox BoxOf(Piece piece) => new(piece.Rect.Min, piece.Rect.Max);

    // The host asks for the panel in front, and its rail answers by opening its drawer.
    public void Show(string panel) => host.BringForward(panel);

    // With no stage to work on, the notice in the dock's place says so once, and only the Stages panel is offered.
    private void DrawRails(Vector2 corner, Vector2 size, float margin)
    {
        // With no stage to work on only the Stages panel is offered, as the way to one.
        var anywhereOnly = bench.Stage is null || bench.IsClosed;

        // Drawers stay open while placing: the library and outliner are still wanted, and placing keeps clear of them.
        foreach (var rail in rails)
        {
            rail.Draw(corner, size, margin, anywhereOnly);
        }
    }
}
