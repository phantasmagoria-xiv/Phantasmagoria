using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// ImGui is only given letter keys while a text box is active, so shortcuts are read from the game's own key state.
internal sealed class StudioShortcuts(IKeyState keys, Workbench bench)
{
    private readonly ShortcutListener listener = new();

    // A bare key, like Delete, may be held to a stricter rule than a Ctrl chord.
    public void Listen(bool hearsChords, bool hearsBareKeys)
    {
        var listening = hearsChords && !ImGui.GetIO().WantTextInput && !Kit.APopupIsOpen;
        var mayEdit = bench.Stage is not null && !bench.IsClosed;
        foreach (var command in listener.Heard(IsDown, listening))
        {
            if (Shortcuts.IsABareKey(command) && !hearsBareKeys)
            {
                continue;
            }

            if (!RunAnywhere(command) && mayEdit && Shortcuts.WorksIn(bench.Workspace, command))
            {
                Run(command);
            }
        }

        bench.DeleteInstead = null;
    }

    private bool IsDown(int key) => key switch
    {
        Shortcuts.ControlKey => ImGui.GetIO().KeyCtrl,
        Shortcuts.ShiftKey => ImGui.GetIO().KeyShift,
        Shortcuts.AltKey => ImGui.GetIO().KeyAlt,
        _ => keys.IsVirtualKeyValid(key) && keys[key],
    };

    // The commands that work without a stage to edit.
    private bool RunAnywhere(StudioCommand command)
    {
        switch (command)
        {
            case StudioCommand.OpenCommandBox:
                bench.CommandBoxIsWanted = true;
                return true;
            case StudioCommand.BuildWorkspace:
                bench.Show(Workspace.Build);
                return true;
            case StudioCommand.LightWorkspace:
                bench.Show(Workspace.Light);
                return true;
            case StudioCommand.PerformWorkspace:
                bench.Show(Workspace.Perform);
                return true;
            case StudioCommand.SwapLayout:
                bench.SwapLayout();
                return true;
            default:
                return false;
        }
    }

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
            case StudioCommand.DeleteSelection when bench.DeleteInstead is { } delete:
                delete();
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
            case StudioCommand.PlaceAgain:
                bench.PlaceAgain();
                break;
            case StudioCommand.FrameSelection:
                bench.FrameSelection();
                break;
        }
    }
}
