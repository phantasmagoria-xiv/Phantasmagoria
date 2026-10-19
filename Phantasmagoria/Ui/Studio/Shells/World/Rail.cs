using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// One side of the game's view: an icon for each panel the workspace docks there, and beside them a drawer for each panel
// open, side by side in the order they were opened. A drawer draws its panel as its column in the window does. The cue pad and the timeline are not
// here: the console holds them.
internal sealed class Rail(RailSide side, Workbench bench, PanelHost host, Drawers drawers, Slots slots)
{
    private const float DrawerWidth = 304f;
    private const float NarrowestDrawer = 200f;
    private const float TallestDrawer = 760f;
    private const float ShortestDrawer = 160f;

    private readonly Piece icons = new($"rail-{side}", slots, side == RailSide.Left ? EdgeSlot.Left : EdgeSlot.Right, stepsAside: false);
    private readonly Dictionary<string, Piece> drawerOf = [];
    private readonly IReadOnlyList<PanelSlot> columns = Rails.SlotsOn(side);
    private float middle = float.NaN;

    public IReadOnlyList<Piece> Pieces => [icons, .. drawerOf.Values];

    // Each panel's drawer is its own piece, so each can be dragged and is kept where it was put.
    private Piece DrawerOf(string panel)
    {
        if (!drawerOf.TryGetValue(panel, out var drawer))
        {
            drawerOf[panel] = drawer = new($"drawer-{panel}", slots, side == RailSide.Left ? EdgeSlot.Left : EdgeSlot.Right, stepsAside: false, inTheWay: false);
        }

        return drawer;
    }

    // The rail stands at the middle of the tallest stretch of its side that is clear of the other pieces and of the
    // game's HUD, and its drawer fills that stretch: it ends above the chat log and not over it. A rail a host dragged
    // stays where it was put, and its drawer opens towards the middle of the screen, clear of the other pieces only.
    public void Draw(Vector2 corner, Vector2 size, float margin)
    {
        IStudioPanel[] panels = [.. columns.SelectMany(host.Docked).Where(panel => !Consoles.Holds(panel.Title))];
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
        var (top, bottom) = (corner.Y + margin, corner.Y + size.Y - margin);
        var appearing = float.IsNaN(middle) || !icons.WasDrawnLately;
        middle = float.IsNaN(middle) ? (top + bottom) / 2f : middle;
        using (var shown = icons.Begin(new Vector2(onTheLeft ? corner.X + margin : corner.X + size.X - margin, middle), new Vector2(onTheLeft ? 0f : 1f, 0.5f)))
        {
            if (shown)
            {
                foreach (var panel in panels)
                {
                    DrawIcon(panel);
                }
            }
        }

        var (near, far) = icons.Rect;
        var opensRightward = (near.X + far.X) / 2f < corner.X + size.X / 2f;
        var width = Math.Clamp(size.X / 2f - icons.Size.X - margin * 3f, Kit.Scaled(NarrowestDrawer), Kit.Scaled(DrawerWidth));
        var (left, right) = opensRightward ? (near.X, far.X + margin + width) : (near.X - margin - width, far.X);
        var shortest = Kit.Scaled(ShortestDrawer);
        var (from, to) = (slots.WasDragged(icons.Id) ? null : EdgeSlots.ClearSpan(top, bottom, left, right, slots.InTheWayOf(icons.Id, withTheHud: true), margin, shortest))
            ?? EdgeSlots.ClearSpan(top, bottom, left, right, slots.InTheWayOf(icons.Id, withTheHud: false), margin, shortest)
            ?? (top, bottom);
        middle = appearing ? (from + to) / 2f : slots.Slid(new Vector2(0f, middle), new Vector2(0f, (from + to) / 2f)).Y;

        var height = Math.Clamp(to - from, shortest, Kit.Scaled(TallestDrawer));
        var step = (width + margin) * (opensRightward ? 1f : -1f);
        var at = new Vector2(opensRightward ? far.X + margin : near.X - margin, middle);
        foreach (var open in drawers.OpenOn(side).ToArray())
        {
            if (panels.FirstOrDefault(panel => panel.Title == open) is not { } panel)
            {
                continue;
            }

            using (var held = DrawerOf(open).Begin(at, new Vector2(opensRightward ? 0f : 1f, 0.5f), width, height))
            {
                if (held)
                {
                    DrawDrawer(panel);
                }
            }

            at.X += step;
        }
    }

    private void DrawIcon(IStudioPanel panel)
    {
        var isOpen = drawers.IsOpen(side, panel.Title);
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
        if (Kit.IconButton(pinned ? FontAwesomeIcon.MapPin : FontAwesomeIcon.Thumbtack, pinTip, lit: pinned, bare: true))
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
            drawers.Close(side, panel.Title);
        }

        using var contents = ImRaii.Child($"contents-{panel.Title}", Vector2.Zero, false);
        if (contents)
        {
            host.Draw(panel);
        }
    }
}
