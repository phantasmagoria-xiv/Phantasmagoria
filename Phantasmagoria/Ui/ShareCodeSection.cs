using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui;

internal sealed class ShareCodeSection(
    SceneRealiser realiser,
    SceneSelection selection,
    FurnishingCatalogue catalogue,
    ShareFileStore files) : IProofSection
{
    private string fileName = string.Empty;
    private string? chosenFile;
    private Scene? arrived;
    private string? outcome;

    public string Title => "Share codes";

    private SceneEditor Editor => realiser.Editor;

    public void Draw()
    {
        if (realiser.Stage is null)
        {
            ImGui.Text("No stage here.");
            return;
        }

        DrawExport();
        ImGui.Separator();
        DrawImport();
        if (outcome is not null)
        {
            ImGui.TextWrapped(outcome);
        }
    }

    private void DrawExport()
    {
        using (new DisabledUnless(!Editor.Current.IsEmpty))
        {
            if (ImGui.Button("Copy share code") && ShareCode.Of(Editor.Current) is { } code)
            {
                ImGui.SetClipboardText(code);
                outcome = $"Copied a share code of {code.Length} characters.";
            }

            ImGui.InputTextWithHint("File name", "a name for the saved code", ref fileName, ShareFileStore.LongestName);
            var name = ShareFileStore.NameFrom(fileName);
            using (new DisabledUnless(name is not null))
            {
                if (ImGui.Button("Save to file") && name is not null && ShareCode.Of(Editor.Current) is { } saved)
                {
                    outcome = files.Save(name, saved) ? $"Saved {name}." : $"Could not save {name}.";
                }
            }
        }
    }

    private void DrawImport()
    {
        if (ImGui.Button("Paste share code"))
        {
            Take(ShareCode.Read(ImGui.GetClipboardText()));
        }

        if (ImGui.BeginCombo("Saved codes", chosenFile ?? "choose a file"))
        {
            foreach (var name in files.Names())
            {
                if (ImGui.Selectable(name, name == chosenFile))
                {
                    chosenFile = name;
                }
            }

            ImGui.EndCombo();
        }

        using (new DisabledUnless(chosenFile is not null))
        {
            if (ImGui.Button("Load from file") && chosenFile is not null)
            {
                if (files.Load(chosenFile) is { } text)
                {
                    Take(ShareCode.Read(text));
                }
                else
                {
                    outcome = $"Could not read {chosenFile}.";
                }
            }
        }

        if (arrived is null)
        {
            return;
        }

        ImGui.Text($"Read: {arrived.Furnishings.Count} furnishings, {arrived.Lights.Count} lights, {arrived.Effects.Count} effects{(arrived.Environment.IsEmpty ? string.Empty : ", and an environment")}.");
        if (ImGui.Button("Replace this stage"))
        {
            Bring(arrived, replacing: true);
        }

        ImGui.SameLine();
        using (new DisabledUnless(arrived.ItemCount() > 0))
        {
            if (ImGui.Button("Add to this stage"))
            {
                Bring(arrived, replacing: false);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Discard"))
        {
            arrived = null;
        }
    }

    private void Take(ShareCodeReading reading)
    {
        arrived = reading.Scene;
        outcome = reading.Refusal;
        if (reading.Scene is not { } scene)
        {
            return;
        }

        arrived = scene.WithoutFurnishings(model => !catalogue.Allows(model));
        var keptOut = scene.Furnishings.Count - arrived.Furnishings.Count;
        outcome = keptOut == 0 ? null : $"{keptOut} furnishings that cannot be placed were left out.";
    }

    // The reach belongs to the plot the code came from, so the stage keeps its own; either way it is one step to undo.
    private void Bring(Scene scene, bool replacing)
    {
        var fresh = scene.WithFreshIds(Guid.NewGuid);
        var brought = replacing
            ? Editor.Apply(current => fresh with { Reach = current.Reach })
            : Editor.Apply(current => current.Joined(fresh));
        if (!brought)
        {
            outcome = "Not added: that would be more than a stage holds.";
            return;
        }

        selection.Select(replacing ? [] : fresh.Ids());
        outcome = replacing ? "The stage was replaced. Undo brings the old one back." : "Added to the stage.";
        arrived = null;
    }
}
