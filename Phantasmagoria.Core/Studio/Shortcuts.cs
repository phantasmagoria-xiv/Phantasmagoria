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
        (new Shortcut(0x31, "1", Ctrl: true), StudioCommand.BuildWorkspace),
        (new Shortcut(0x32, "2", Ctrl: true), StudioCommand.LightWorkspace),
        (new Shortcut(0x33, "3", Ctrl: true), StudioCommand.PerformWorkspace),
    ];

    public static string LabelOf(StudioCommand command) => All.First(entry => entry.Command == command).Keys.Label;

    public static string WithShortcut(string what, StudioCommand command) => $"{what} ({LabelOf(command)})";

    public static StudioCommand For(Workspace workspace) => workspace switch
    {
        Workspace.Light => StudioCommand.LightWorkspace,
        Workspace.Perform => StudioCommand.PerformWorkspace,
        _ => StudioCommand.BuildWorkspace,
    };
}

// Turns keys held into commands given once per press. A key already down when listening starts gives nothing until pressed again.
public sealed class ShortcutListener
{
    private readonly HashSet<int> held = [];

    public IReadOnlyList<StudioCommand> Heard(Func<int, bool> isDown, bool listening)
    {
        var (ctrl, shift) = (isDown(Shortcuts.ControlKey), isDown(Shortcuts.ShiftKey));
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
                if (keys.Key == key && keys.Ctrl == ctrl && keys.Shift == shift)
                {
                    (heard ??= []).Add(command);
                }
            }
        }

        return heard ?? (IReadOnlyList<StudioCommand>)[];
    }
}
