using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

internal sealed class HistoryTools(Workbench bench)
{
    public void Draw(string? whyNot)
    {
        if (Kit.IconButton(FontAwesomeIcon.Undo, Shortcuts.WithShortcut("Undo", StudioCommand.Undo), whyNot ?? (bench.Editor.CanUndo ? null : "Nothing to undo.")))
        {
            bench.Undo();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Redo, Shortcuts.WithShortcut("Redo", StudioCommand.Redo), whyNot ?? (bench.Editor.CanRedo ? null : "Nothing to redo.")))
        {
            bench.Redo();
        }
    }
}
