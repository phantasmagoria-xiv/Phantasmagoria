using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Ui;

internal sealed class TableauSection(SceneRealiser realiser) : IProofSection
{
    public string Title => "Tableau";

    public void Draw()
    {
        if (realiser.Stage is not { } stage)
        {
            ImGui.Text("No stage here. Scenes exist only inside a house or on its yard.");
            return;
        }

        var editor = realiser.Editor;
        var scene = editor.Current;
        ImGui.Text($"Stage {stage.Key}");
        ImGui.Text($"Furnishings {scene.Furnishings.Count}/{SceneBudget.Furnishings}, lights {scene.Lights.Count}/{SceneBudget.Lights}, effects {scene.Effects.Count}/{SceneBudget.Effects}");
        ImGui.Text(realiser.HasUnsavedChanges ? "Saving…" : "Saved");

        using (new DisabledUnless(editor.CanUndo))
        {
            if (ImGui.Button("Undo"))
            {
                editor.Undo();
            }
        }

        ImGui.SameLine();
        using (new DisabledUnless(editor.CanRedo))
        {
            if (ImGui.Button("Redo"))
            {
                editor.Redo();
            }
        }

        ImGui.SameLine();
        using (new DisabledUnless(!scene.IsEmpty))
        {
            if (ImGui.Button("Clear this stage"))
            {
                editor.Apply(_ => Scene.Empty);
            }
        }
    }
}
