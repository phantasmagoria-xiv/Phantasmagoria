using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Studio;

// ImGui is only given letter keys while a text box is active, so shortcuts are read from the game's own key state.
internal sealed class StudioShortcuts(IKeyState keys, Workbench bench)
{
    private readonly ShortcutListener listener = new();

    public void Listen(bool studioHasFocus)
    {
        var listening = studioHasFocus && bench.Stage is not null && !ImGui.GetIO().WantTextInput;
        foreach (var command in listener.Heard(IsDown, listening))
        {
            Run(command);
        }
    }

    private bool IsDown(int key) => key switch
    {
        Shortcuts.ControlKey => ImGui.GetIO().KeyCtrl,
        Shortcuts.ShiftKey => ImGui.GetIO().KeyShift,
        _ => keys.IsVirtualKeyValid(key) && keys[key],
    };

    private void Run(StudioCommand command)
    {
        switch (command)
        {
            case StudioCommand.Undo:
                bench.Undo();
                break;
            case StudioCommand.Redo:
                bench.Redo();
                break;
            case StudioCommand.DeleteSelection:
                bench.DeleteSelection();
                break;
            case StudioCommand.DuplicateSelection:
                bench.DuplicateSelection();
                break;
            case StudioCommand.SelectEverything:
                bench.SelectEverything();
                break;
            case StudioCommand.HideOrShowSelection:
                bench.HideOrShowSelection();
                break;
        }
    }
}
