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
    private const float LibraryWidth = 400f;
    private const float GripWidth = 6f;
    private const float TallestDrawer = 760f;
    private const float ShortestDrawer = 160f;

    private readonly Piece icons = new($"rail-{side}", slots, side == RailSide.Left ? EdgeSlot.Left : EdgeSlot.Right, stepsAside: false);
    private readonly Dictionary<string, Piece> drawerOf = [];
    private readonly IReadOnlyList<PanelSlot> columns = Rails.SlotsOn(side);
    private float middle = float.NaN;
    private (string Panel, float From, float Width)? resizing;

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
        var widest = MathF.Max(Kit.Scaled(WorldShellLayout.NarrowestDrawer), size.X / 2f - icons.Size.X - margin * 3f);
        float WidthOf(string panel) => Math.Clamp(
            Kit.Scaled(Pins.WidthOf(panel) ?? (panel == Workspaces.Library ? LibraryWidth : DrawerWidth)), Kit.Scaled(WorldShellLayout.NarrowestDrawer), widest);
        var width = drawers.InFrontOn(side) is { } front ? WidthOf(front) : Kit.Scaled(DrawerWidth);
        var (left, right) = opensRightward ? (near.X, far.X + margin + width) : (near.X - margin - width, far.X);
        var shortest = Kit.Scaled(ShortestDrawer);
        var (from, to) = (slots.WasDragged(icons.Id) ? null : EdgeSlots.ClearSpan(top, bottom, left, right, slots.InTheWayOf(icons.Id, withTheHud: true), margin, shortest))
            ?? EdgeSlots.ClearSpan(top, bottom, left, right, slots.InTheWayOf(icons.Id, withTheHud: false), margin, shortest)
            ?? (top, bottom);
        middle = appearing ? (from + to) / 2f : slots.Slid(new Vector2(0f, middle), new Vector2(0f, (from + to) / 2f)).Y;

        var height = Math.Clamp(to - from, shortest, Kit.Scaled(TallestDrawer));
        var at = new Vector2(opensRightward ? far.X + margin : near.X - margin, middle);
        var open = drawers.OpenOn(side).ToArray();
        var placed = open.Select(DrawerOf).Where(drawer => slots.WasDragged(drawer.Id) && drawer.WasDrawnLately).Select(drawer => drawer.Rect).ToList();
        foreach (var title in open)
        {
            if (panels.FirstOrDefault(panel => panel.Title == title) is not { } panel)
            {
                continue;
            }

            var drawer = DrawerOf(title);
            var drawerWidth = WidthOf(title);
            var ownPlace = slots.WasDragged(drawer.Id);
            if (!ownPlace)
            {
                at.X = ClearOf(placed, at, drawerWidth, height, opensRightward, margin);
            }

            using (var held = drawer.Begin(at, new Vector2(opensRightward ? 0f : 1f, 0.5f), drawerWidth, height))
            {
                if (held)
                {
                    DrawDrawer(panel);
                    DrawGrip(title, drawerWidth, opensRightward);
                }
            }

            if (!ownPlace)
            {
                at.X += (drawerWidth + margin) * (opensRightward ? 1f : -1f);
            }
        }
    }

    // A drawer the rail places steps past the drawers the host put somewhere of their own, so none covers another.
    private static float ClearOf(IReadOnlyList<(Vector2 Min, Vector2 Max)> placed, Vector2 at, float width, float height, bool opensRightward, float margin)
    {
        var x = at.X;
        for (var step = 0; step <= placed.Count; step++)
        {
            var (left, right) = opensRightward ? (x, x + width) : (x - width, x);
            var (top, bottom) = (at.Y - height / 2f, at.Y + height / 2f);
            var hit = placed.FirstOrDefault(box => box.Min.X < right && box.Max.X > left && box.Min.Y < bottom && box.Max.Y > top);
            if (hit == default)
            {
                break;
            }

            x = opensRightward ? hit.Max.X + margin : hit.Min.X - margin;
        }

        return x;
    }

    private WorldShellLayout Pins => bench.Layouts.Layout.InTheWorld;

    // The drawer's outer edge, dragged to make it wider or narrower. Kept for that panel once let go.
    private void DrawGrip(string panel, float width, bool opensRightward)
    {
        var (corner, size) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        var grip = Kit.Scaled(GripWidth);
        ImGui.SetCursorScreenPos(new Vector2(opensRightward ? corner.X + size.X - grip : corner.X, corner.Y + Kit.Scaled(10f)));
        ImGui.InvisibleButton($"##widen-{panel}", new Vector2(grip, MathF.Max(1f, size.Y - Kit.Scaled(20f))));
        var (hovered, active) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        if (hovered || active)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            var x = opensRightward ? corner.X + size.X - grip / 2f : corner.X + grip / 2f;
            ImGui.GetForegroundDrawList().AddLine(new Vector2(x, corner.Y + Kit.Scaled(10f)), new Vector2(x, corner.Y + size.Y - Kit.Scaled(10f)), Palette.Packed(Palette.Accent), Kit.Scaled(2f));
        }

        Kit.Tip(active ? null : "Drag to resize");
        if (ImGui.IsItemActivated())
        {
            resizing = (panel, ImGui.GetMousePos().X, width);
        }

        if (active && resizing is { } dragging && dragging.Panel == panel)
        {
            var moved = (ImGui.GetMousePos().X - dragging.From) * (opensRightward ? 1f : -1f);
            bench.Layouts.Change(layout => layout.WithWorld(layout.InTheWorld.WithDrawerWidth(panel, (dragging.Width + moved) / Kit.Scale)));
        }
        else if (resizing is { } done && done.Panel == panel && !active)
        {
            resizing = null;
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
