namespace Phantasmagoria.Core.Studio;

// The two layouts of the one Studio: its window, or its parts standing round the edges of the game's view.
public enum Shell
{
    Classic,
    World,
}

public static class ShellNames
{
    public static string Of(Shell shell) => shell == Shell.World ? "World-first" : "Classic window";

    // What a layout may be called in chat: /phantasm layout classic, /phantasm layout world.
    public static Shell? Read(string word) => word.Trim().ToLowerInvariant() switch
    {
        "classic" or "window" => Shell.Classic,
        "world" or "world-first" or "worldfirst" => Shell.World,
        _ => null,
    };
}

// Follows the layout the setting asks for, and changes over only in a frame where nothing is in the hand: no text being
// typed, no menu open, no mouse button down. A World-first that could not be drawn is left for the classic window at once,
// and not gone back to for the rest of the session.
public sealed class ShellSwitch(Shell first)
{
    public Shell InForce { get; private set; } = first;

    public bool WorldIsFaulted { get; private set; }

    // True in the frame the layout changes.
    public bool Follow(Shell wanted, bool somethingIsInTheHand)
    {
        var next = WorldIsFaulted ? Shell.Classic : wanted;
        if (next == InForce || (somethingIsInTheHand && !WorldIsFaulted))
        {
            return false;
        }

        InForce = next;
        return true;
    }

    public void GiveUpOnWorld() => WorldIsFaulted = true;
}
