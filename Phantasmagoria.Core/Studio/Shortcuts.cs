namespace Phantasmagoria.Core.Studio;

public enum StudioCommand
{
    Undo,
    Redo,
    DeleteSelection,
    DuplicateSelection,
    SelectEverything,
    HideOrShowSelection,
    OpenCommandBox,
    PlaceAgain,
    BuildWorkspace,
    LightWorkspace,
    PerformWorkspace,
    FrameSelection,
    SwapLayout,
    Focus,
}

// Keys are Windows virtual-key codes.
public readonly record struct Shortcut(int Key, string KeyName, bool Ctrl = false, bool Shift = false)
{
    public string Label => $"{(Ctrl ? "Ctrl+" : string.Empty)}{(Shift ? "Shift+" : string.Empty)}{KeyName}";
}

public static class Shortcuts
{
    public const int ShiftKey = 0x10;
    public const int ControlKey = 0x11;
    public const int AltKey = 0x12;

    public static readonly IReadOnlyList<(Shortcut Keys, StudioCommand Command)> All =
    [
        (new Shortcut(0x5A, "Z", Ctrl: true), StudioCommand.Undo),
        (new Shortcut(0x59, "Y", Ctrl: true), StudioCommand.Redo),
        (new Shortcut(0x5A, "Z", Ctrl: true, Shift: true), StudioCommand.Redo),
        (new Shortcut(0x2E, "Delete"), StudioCommand.DeleteSelection),
        (new Shortcut(0x44, "D", Ctrl: true), StudioCommand.DuplicateSelection),
        (new Shortcut(0x41, "A", Ctrl: true), StudioCommand.SelectEverything),
        (new Shortcut(0x48, "H", Ctrl: true), StudioCommand.HideOrShowSelection),
        (new Shortcut(0x4B, "K", Ctrl: true), StudioCommand.OpenCommandBox),
        (new Shortcut(0x50, "P", Ctrl: true), StudioCommand.PlaceAgain),
        (new Shortcut(0x46, "F", Ctrl: true), StudioCommand.FrameSelection),
        (new Shortcut(0x31, "1", Ctrl: true), StudioCommand.BuildWorkspace),
        (new Shortcut(0x32, "2", Ctrl: true), StudioCommand.LightWorkspace),
        (new Shortcut(0x33, "3", Ctrl: true), StudioCommand.PerformWorkspace),
        (new Shortcut(0x4C, "L", Ctrl: true), StudioCommand.SwapLayout),
        (new Shortcut(0xC0, "`"), StudioCommand.Focus),
    ];

    public static string LabelOf(StudioCommand command) => All.First(entry => entry.Command == command).Keys.Label;

    // The Studio's own shortcut a key for a cue would also set off, when it is one.
    public static StudioCommand? TakenBy(KeyBinding binding) => binding.Alt
        ? null
        : All.Where(entry => entry.Keys.Key == binding.Key && entry.Keys.Ctrl == binding.Ctrl && entry.Keys.Shift == binding.Shift)
            .Select(entry => (StudioCommand?)entry.Command)
            .FirstOrDefault();

    public static string NameOf(StudioCommand command) => command switch
    {
        StudioCommand.Undo => "Undo",
        StudioCommand.Redo => "Redo",
        StudioCommand.DeleteSelection => "Delete",
        StudioCommand.DuplicateSelection => "Duplicate",
        StudioCommand.SelectEverything => "Select everything",
        StudioCommand.HideOrShowSelection => "Hide or show",
        StudioCommand.OpenCommandBox => "the command box",
        StudioCommand.PlaceAgain => "Place again",
        StudioCommand.FrameSelection => "Frame the selection",
        StudioCommand.BuildWorkspace => "the Build workspace",
        StudioCommand.LightWorkspace => "the Light workspace",
        StudioCommand.SwapLayout => "swapping the Studio's layout",
        StudioCommand.Focus => "Focus",
        _ => "the Perform workspace",
    };

    // A key pressed with nothing held, which a hand on the keyboard to play may press without meaning the Studio.
    public static bool IsABareKey(StudioCommand command) => All.Any(entry => entry.Command == command && !entry.Keys.Ctrl);

    public static string WithShortcut(string what, StudioCommand command) => $"{what} ({LabelOf(command)})";

    // Perform shows nothing of the selection, so there only what does not touch it is listened for.
    public static bool WorksIn(Workspace workspace, StudioCommand command) =>
        workspace != Workspace.Perform
        || command is StudioCommand.Undo or StudioCommand.Redo or StudioCommand.OpenCommandBox
            or StudioCommand.BuildWorkspace or StudioCommand.LightWorkspace or StudioCommand.PerformWorkspace or StudioCommand.SwapLayout or StudioCommand.Focus;

    public static StudioCommand For(Workspace workspace) => workspace switch
    {
        Workspace.Light => StudioCommand.LightWorkspace,
        Workspace.Perform => StudioCommand.PerformWorkspace,
        _ => StudioCommand.BuildWorkspace,
    };
}

// Focus hides the whole of World-first and leaves the scene, the cue keys and the command box working.
public static class FocusMode
{
    public static bool Hears(StudioCommand command, bool isFocused) =>
        !isFocused || command is StudioCommand.OpenCommandBox or StudioCommand.Focus;

    // Its key hides the Studio only while the Studio was the last thing touched. With everything hidden there is
    // nothing left to touch, so the same key brings it back whenever a chord would be heard.
    public static bool HearsTheKey(bool isFocused, bool hearsBareKeys) => isFocused || hearsBareKeys;
}

// Turns keys held into commands given once per press. A key already down when listening starts gives nothing until pressed again.
// Ctrl held with Alt is how some keyboards type letters (AltGr), so it is never a Ctrl shortcut.
public sealed class ShortcutListener
{
    private readonly HashSet<int> held = [];

    public IReadOnlyList<StudioCommand> Heard(Func<int, bool> isDown, bool listening)
    {
        var (ctrl, shift, alt) = (isDown(Shortcuts.ControlKey), isDown(Shortcuts.ShiftKey), isDown(Shortcuts.AltKey));
        List<StudioCommand>? heard = null;
        foreach (var key in Shortcuts.All.Select(entry => entry.Keys.Key).Distinct())
        {
            if (!isDown(key))
            {
                held.Remove(key);
                continue;
            }

            if (!held.Add(key) || !listening)
            {
                continue;
            }

            foreach (var (keys, command) in Shortcuts.All)
            {
                if (keys.Key == key && keys.Ctrl == ctrl && keys.Shift == shift && !(keys.Ctrl && alt))
                {
                    (heard ??= []).Add(command);
                }
            }
        }

        return heard ?? (IReadOnlyList<StudioCommand>)[];
    }
}
