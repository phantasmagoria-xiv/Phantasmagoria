namespace Phantasmagoria.Core.Studio;

// The Studio says once that it has a second layout, and asks which to wear. Whoever already wears World-first somewhere
// has found it and is not asked. It is never said in the middle of a show.
public static class ShellPrompt
{
    public static bool HasFoundIt(StudioLayout layout) => Workspaces.All.Any(arrangement => layout.ShellIn(arrangement.Workspace) == Shell.World);

    public static bool IsDue(StudioLayout layout) => !layout.ShellPromptSeen && !HasFoundIt(layout);

    public static bool MayBeShown(StudioLayout layout, bool aCueIsPlaying, bool isLiveWithGuests) =>
        IsDue(layout) && !aCueIsPlaying && !isLiveWithGuests;

    // World-first is worked with a mouse, so a host on a pad is told to keep the window.
    public static Shell Recommended(bool theGameIsOnAPad) => theGameIsOnAPad ? Shell.Classic : Shell.World;

    // Either answer is the last time it is asked. A workspace given a layout of its own keeps it.
    public static StudioLayout Answered(StudioLayout layout, Shell chosen) => layout with { Shell = chosen, ShellPromptSeen = true };

    // Found without being asked: there is nothing left to say.
    public static StudioLayout Settled(StudioLayout layout) => !layout.ShellPromptSeen && HasFoundIt(layout) ? layout with { ShellPromptSeen = true } : layout;
}
