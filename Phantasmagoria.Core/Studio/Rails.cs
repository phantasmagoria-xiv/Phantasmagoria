using System.Collections.Immutable;

namespace Phantasmagoria.Core.Studio;

public enum RailSide
{
    Left,
    Right,
}

// World-first has no columns. What the window shows on the left, in the middle and below stands on the left rail, and
// what it shows on the right stands on the right one, so a panel added to a workspace finds its rail by itself.
public static class Rails
{
    public static readonly IReadOnlyList<RailSide> Sides = Enum.GetValues<RailSide>();

    public static RailSide SideOf(PanelSlot slot) => slot == PanelSlot.Right ? RailSide.Right : RailSide.Left;

    public static IReadOnlyList<PanelSlot> SlotsOn(RailSide side) => [.. Enum.GetValues<PanelSlot>().Where(slot => SideOf(slot) == side)];

    public static IReadOnlyList<string> On(WorkspaceArrangement arrangement, RailSide side) => [.. SlotsOn(side).SelectMany(arrangement.In)];

    // What a rail shows as icons: its panels but the two the console holds.
    public static IReadOnlyList<string> DrawersOn(WorkspaceArrangement arrangement, RailSide side) => [.. On(arrangement, side).Where(panel => !Consoles.Holds(panel))];
}

// The show console of World-first: the cue pad as a deck along the bottom of the game's view with the timeline as a strip
// above it. Perform is the console and nothing else. Light raises it when asked, to write cues. Build has none.
public static class Consoles
{
    public static readonly IReadOnlyList<string> Panels = [Workspaces.CuePad, Workspaces.Timeline];

    public static bool Holds(string panel) => Panels.Contains(panel);

    public static bool IsUp(Workspace workspace, WorldShellLayout kept) =>
        workspace == Workspace.Perform || (workspace == Workspace.Light && kept.ConsoleRaised);

    // A panel of the console was asked for from elsewhere: the console comes up, and the strip opens for the timeline.
    public static WorldShellLayout Showing(string panel, WorldShellLayout kept) => panel == Workspaces.Timeline
        ? kept with { ConsoleRaised = true, TimelineOpen = true }
        : Holds(panel) ? kept with { ConsoleRaised = true } : kept;
}

// What World-first keeps of its own between sessions. It is kept, asleep, while the classic window is in use.
// Slots holds only the pieces a host dragged, by name. The rest stand at home, or step aside from the game's HUD.
public sealed record WorldShellLayout(
    bool LeftPinned = false,
    bool RightPinned = false,
    bool ConsoleRaised = false,
    bool TimelineOpen = false,
    bool OverTheHud = false,
    ImmutableSortedDictionary<string, KeptSlot>? Slots = null,
    PickingReach Picking = PickingReach.MarkersAndItems,
    ShellFading Fade = ShellFading.ALittle,
    bool Solid = false,
    bool LessMotion = false,
    ImmutableSortedDictionary<string, float>? DrawerWidths = null)
{
    // How wide a drawer may be made by dragging its edge, in unscaled pixels.
    public const float NarrowestDrawer = 200f;
    public const float WidestDrawer = 720f;

    public static readonly WorldShellLayout Default = new();

    public bool Equals(WorldShellLayout? other) =>
        other is not null
        && (LeftPinned, RightPinned, ConsoleRaised, TimelineOpen, OverTheHud) == (other.LeftPinned, other.RightPinned, other.ConsoleRaised, other.TimelineOpen, other.OverTheHud)
        && Picking == other.Picking
        && (Fade, Solid, LessMotion) == (other.Fade, other.Solid, other.LessMotion)
        && (Slots ?? NoSlots).SequenceEqual(other.Slots ?? NoSlots)
        && (DrawerWidths ?? NoWidths).SequenceEqual(other.DrawerWidths ?? NoWidths);

    public override int GetHashCode() => HashCode.Combine(LeftPinned, RightPinned, ConsoleRaised, TimelineOpen, OverTheHud, (Slots ?? NoSlots).Count);

    private static readonly ImmutableSortedDictionary<string, KeptSlot> NoSlots = ImmutableSortedDictionary.Create<string, KeptSlot>(StringComparer.Ordinal);
    private static readonly ImmutableSortedDictionary<string, float> NoWidths = ImmutableSortedDictionary.Create<string, float>(StringComparer.Ordinal);

    public float? WidthOf(string panel) => DrawerWidths is not null && DrawerWidths.TryGetValue(panel, out var width) ? width : null;

    public WorldShellLayout WithDrawerWidth(string panel, float width) =>
        this with { DrawerWidths = (DrawerWidths ?? NoWidths).SetItem(panel, Math.Clamp(width, NarrowestDrawer, WidestDrawer)) };

    public bool HasMovedPieces => Slots is { IsEmpty: false };

    public KeptSlot? SlotOf(string piece) => Slots is not null && Slots.TryGetValue(piece, out var kept) ? kept : null;

    public WorldShellLayout WithSlot(string piece, KeptSlot kept) => this with { Slots = (Slots ?? NoSlots).SetItem(piece, kept) };

    public WorldShellLayout WithoutSlot(string piece) => Slots is null ? this : this with { Slots = Slots.Remove(piece) is { IsEmpty: false } left ? left : null };

    // Put everything back: every piece goes home at its own size, and is the survey's to move again.
    public WorldShellLayout WithEverythingBack() => this with { Slots = null, DrawerWidths = null };

    // A place that cannot be read is forgotten, and its piece stands at home.
    public WorldShellLayout Sound()
    {
        var sound = Slots?.Where(pair => pair.Key is not null && pair.Value.IsSound).ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var widths = DrawerWidths?.Where(pair => pair.Key is not null && float.IsFinite(pair.Value))
            .ToImmutableSortedDictionary(pair => pair.Key, pair => Math.Clamp(pair.Value, NarrowestDrawer, WidestDrawer), StringComparer.Ordinal);
        return this with { Slots = sound is { IsEmpty: false } ? sound : null, DrawerWidths = widths is { IsEmpty: false } ? widths : null, Picking
 = Enum.IsDefined(Picking) ? Picking : PickingReach.MarkersAndItems, Fade = Enum.IsDefined(Fade) ? Fade : ShellFading.ALittle };
    }

    public bool IsPinned(RailSide side) => side == RailSide.Left ? LeftPinned : RightPinned;

    public WorldShellLayout WithPin(RailSide side, bool pinned) =>
        side == RailSide.Left ? this with { LeftPinned = pinned } : this with { RightPinned = pinned };
}

// Which panel is in front on each side, carried from one layout to the other when they swap.
public readonly record struct ShellHandover(string? LeftInFront, string? RightInFront)
{
    public string? InFrontOn(RailSide side) => side == RailSide.Left ? LeftInFront : RightInFront;
}

// The drawers of World-first: any number open a side, each holding one panel of its rail, in the order they were opened.
// The one opened last is the one in front.
public sealed class Drawers
{
    private readonly List<string>[] open = [.. Rails.Sides.Select(_ => new List<string>())];

    public ShellHandover Handover => new(InFrontOn(RailSide.Left), InFrontOn(RailSide.Right));

    public IReadOnlyList<string> OpenOn(RailSide side) => open[(int)side];

    public string? InFrontOn(RailSide side) => open[(int)side].LastOrDefault();

    public bool IsOpen(RailSide side, string panel) => open[(int)side].Contains(panel);

    public void Show(RailSide side, string panel)
    {
        if (!IsOpen(side, panel))
        {
            open[(int)side].Add(panel);
        }
    }

    public void Close(RailSide side, string panel) => open[(int)side].Remove(panel);

    public void Close(RailSide side) => open[(int)side].Clear();

    // The rail's icon opens its panel beside any already open, and closes it when it is open. True when it opened.
    public bool Toggle(RailSide side, string panel)
    {
        if (IsOpen(side, panel))
        {
            Close(side, panel);
            return false;
        }

        Show(side, panel);
        return true;
    }

    public bool WouldLetGo(WorldShellLayout pins) => Rails.Sides.Any(side => OpenOn(side).Count > 0 && !pins.IsPinned(side));

    // The world was clicked, something was picked up to place, or Esc was pressed: every drawer not pinned closes.
    public void LetGo(WorldShellLayout pins)
    {
        foreach (var side in Rails.Sides)
        {
            if (!pins.IsPinned(side))
            {
                Close(side);
            }
        }
    }

    // A drawer whose panel has left its rail, for another workspace or a window of its own, has nothing to hold.
    public void KeepTo(RailSide side, IEnumerable<string> onTheRail) => open[(int)side].RemoveAll(panel => !onTheRail.Contains(panel));

    // Coming from the window, a pinned side opens a drawer on what was in front there. One not pinned stays out of the way.
    public void Take(ShellHandover handover, WorldShellLayout pins)
    {
        foreach (var side in Rails.Sides)
        {
            if (pins.IsPinned(side) && handover.InFrontOn(side) is { } panel)
            {
                Show(side, panel);
            }
        }
    }
}
