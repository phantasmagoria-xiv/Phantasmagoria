using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// One side of the game's view: an icon for each panel the workspace docks there, and beside them the drawer that holds
// whichever is open. The drawer draws the panel as its column in the window does. The cue pad and the timeline are not
// here: the console holds them.
internal sealed class Rail(RailSide side, Workbench bench, PanelHost host, Drawers drawers)
{
    private const float DrawerWidth = 304f;
    private const float NarrowestDrawer = 200f;
    private const float TallestDrawer = 760f;
    private const float ShortestDrawer = 160f;

    private readonly Piece icons = new($"rail-{side}");
    private readonly Piece drawer = new($"drawer-{side}");
    private readonly IReadOnlyList<PanelSlot> slots = Rails.SlotsOn(side);

    public IReadOnlyList<Piece> Pieces => [icons, drawer];

    // Between the capsules above and the dock below, at the middle of its side.
    public void Draw(Vector2 corner, Vector2 size, float margin, float top, float bottom)
    {
        IStudioPanel[] panels = [.. slots.SelectMany(host.Docked).Where(panel => !Consoles.Holds(panel.Title))];
        foreach (var panel in panels)
        {
            if (host.IsWantedInFront(panel))
            {
                drawers.Show(side, panel.Title);
            }
        }

        drawers.KeepTo(side, panels.Select(panel => panel.Title));
        if (panels.Length == 0)
        {
            return;
        }

        var onTheLeft = side == RailSide.Left;
        var pivot = new Vector2(onTheLeft ? 0f : 1f, 0.5f);
        var edge = new Vector2(onTheLeft ? corner.X + margin : corner.X + size.X - margin, (top + bottom) / 2f);
        using (var shown = icons.Begin(edge, pivot))
        {
            if (shown)
            {
                foreach (var panel in panels)
                {
                    DrawIcon(panel);
                }
            }
        }

        if (panels.FirstOrDefault(panel => panel.Title == drawers.OpenOn(side)) is not { } open)
        {
            return;
        }

        var beside = icons.Size.X + margin;
        var width = Math.Clamp(size.X / 2f - beside - margin * 2f, Kit.Scaled(NarrowestDrawer), Kit.Scaled(DrawerWidth));
        var height = Math.Clamp(bottom - top, Kit.Scaled(ShortestDrawer), Kit.Scaled(TallestDrawer));
        using var held = drawer.Begin(edge + new Vector2(onTheLeft ? beside : -beside, 0f), pivot, width, height);
        if (held)
        {
            DrawDrawer(open);
        }
    }

    private void DrawIcon(IStudioPanel panel)
    {
        var isOpen = drawers.OpenOn(side) == panel.Title;
        if (!Kit.IconButton(panel.Icon, isOpen ? $"Close the {panel.Title} panel" : panel.Title, lit: isOpen) || !drawers.Toggle(side, panel.Title))
        {
            return;
        }

        if (panel is IHearsItsTab hearing)
        {
            hearing.TabWasClicked();
        }
        else
        {
            bench.LookAtTheSelection();
        }
    }

    private void DrawDrawer(IStudioPanel panel)
    {
        ImGui.AlignTextToFramePadding();
        Kit.Icon(panel.Icon, Palette.Accent);
        ImGui.SameLine();
        Kit.Heading(panel.Title);
        ImGui.SameLine();
        var buttons = Kit.IconButtonWidth * 3f + ImGui.GetStyle().ItemSpacing.X * 2f;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - buttons));
        var pinned = bench.Layouts.Layout.InTheWorld.IsPinned(side);
        var pinTip = pinned
            ? "Pinned open. Click to let this drawer close when the world is clicked or something is picked up to place."
            : "Keep this drawer open when the world is clicked or something is picked up to place";
        if (Kit.IconButton(FontAwesomeIcon.Thumbtack, pinTip, lit: pinned, bare: true))
        {
            bench.Layouts.Change(layout => layout.WithWorld(layout.InTheWorld.WithPin(side, !pinned)));
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"Open {panel.Title} as a window", bare: true))
        {
            host.Float(panel);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "Close this drawer", bare: true))
        {
            drawers.Close(side);
        }

        using var contents = ImRaii.Child($"contents-{panel.Title}", Vector2.Zero, false);
        if (contents)
        {
            host.Draw(panel);
        }
    }
}
