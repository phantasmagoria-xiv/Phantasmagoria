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
public sealed record WorldShellLayout(bool LeftPinned = false, bool RightPinned = false, bool ConsoleRaised = false, bool TimelineOpen = false)
{
    public static readonly WorldShellLayout Default = new();

    public bool IsPinned(RailSide side) => side == RailSide.Left ? LeftPinned : RightPinned;

    public WorldShellLayout WithPin(RailSide side, bool pinned) =>
        side == RailSide.Left ? this with { LeftPinned = pinned } : this with { RightPinned = pinned };
}

// Which panel is in front on each side, carried from one layout to the other when they swap.
public readonly record struct ShellHandover(string? LeftInFront, string? RightInFront)
{
    public string? InFrontOn(RailSide side) => side == RailSide.Left ? LeftInFront : RightInFront;
}

// The drawers of World-first: at most one open a side, each holding one panel of its rail.
public sealed class Drawers
{
    private readonly string?[] open = new string?[Rails.Sides.Count];

    public ShellHandover Handover => new(OpenOn(RailSide.Left), OpenOn(RailSide.Right));

    public string? OpenOn(RailSide side) => open[(int)side];

    public void Show(RailSide side, string panel) => open[(int)side] = panel;

    public void Close(RailSide side) => open[(int)side] = null;

    // The rail's icon opens its panel, and closes it when it is the one open. True when it opened.
    public bool Toggle(RailSide side, string panel)
    {
        open[(int)side] = OpenOn(side) == panel ? null : panel;
        return OpenOn(side) is not null;
    }

    public bool WouldLetGo(WorldShellLayout pins) => Rails.Sides.Any(side => OpenOn(side) is not null && !pins.IsPinned(side));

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
    public void KeepTo(RailSide side, IEnumerable<string> onTheRail)
    {
        if (OpenOn(side) is { } panel && !onTheRail.Contains(panel))
        {
            Close(side);
        }
    }

    // Coming from the window, a pinned drawer opens on what was in front there. One not pinned stays out of the way.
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
