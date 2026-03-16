using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// A whole stage as text: to keep in a file, or to hand to another host.
internal sealed class ShareCodePanel(Workbench bench, FurnishingCatalogue catalogue, ShareFileStore files) : IStudioPanel
{
    private string fileName = string.Empty;
    private string? chosenFile;
    private IReadOnlyList<string>? fileNames;
    private Scene? arrived;
    private string? outcome;

    public string Title => "Share codes";

    public FontAwesomeIcon Icon => FontAwesomeIcon.ShareAlt;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        using (var table = ImRaii.Table("share-codes", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.NoSavedSettings))
        {
            if (table)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                DrawExport();
                ImGui.TableNextColumn();
                DrawImport();
            }
        }

        if (outcome is not null)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, outcome, Palette.Accent);
        }
    }

    private void DrawExport()
    {
        Kit.Heading("Out of this stage");
        var empty = bench.Scene.IsEmpty ? "The stage is empty." : null;
        if (Kit.IconTextButton(FontAwesomeIcon.Copy, "Copy share code", "Copy this whole stage to the clipboard as text.", empty) && ShareCode.Of(bench.Scene) is { } code)
        {
            ImGui.SetClipboardText(code);
            outcome = $"Copied ({code.Length} characters).";
        }

        var saveWidth = Kit.ButtonWidth("Save to file") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##file-name", "file name", ref fileName, ShareFileStore.LongestName);
        var name = ShareFileStore.NameFrom(fileName);
        ImGui.SameLine();
        if (Kit.Button("Save to file", "Keep this stage's code in a file on this computer.", empty ?? (name is null ? "Type a file name without slashes or other special characters." : null))
            && name is not null
            && ShareCode.Of(bench.Scene) is { } saved)
        {
            outcome = files.Save(name, saved) ? $"Saved {name}." : $"Could not save {name}.";
            fileNames = null;
        }
    }

    private void DrawImport()
    {
        Kit.Heading("Into this stage");
        if (Kit.IconTextButton(FontAwesomeIcon.Paste, "Paste share code", "Read a share code from the clipboard. Nothing changes until you choose what to do with it."))
        {
            Take(ShareCode.Read(ImGui.GetClipboardText()));
        }

        var loadWidth = Kit.ButtonWidth("Load") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - loadWidth, Kit.Scaled(80f)));
        using (var combo = ImRaii.Combo("##saved-codes", chosenFile ?? "choose a saved code"))
        {
            if (combo)
            {
                fileNames ??= files.Names();
                if (fileNames.Count == 0)
                {
                    Kit.Muted("No saved codes.");
                }

                foreach (var name in fileNames)
                {
                    if (ImGui.Selectable(name, name == chosenFile))
                    {
                        chosenFile = name;
                    }
                }
            }
            else
            {
                fileNames = null;
            }
        }

        ImGui.SameLine();
        if (Kit.Button("Load", "Read the chosen file. Nothing changes until you choose what to do with it.", chosenFile is null ? "Choose a saved code first." : null) && chosenFile is not null)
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

        if (arrived is null)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextWrapped($"Read: {arrived.Furnishings.Count} furnishings, {arrived.Lights.Count} lights, {arrived.Effects.Count} effects{(arrived.Environment.IsEmpty ? string.Empty : ", and an environment")}.");
        if (Confirm.Button("Replace this stage", "Everything on this stage will be replaced by what was read. Undo brings the old stage back.", "Replace it"))
        {
            Bring(arrived, replacing: true);
            return;
        }

        ImGui.SameLine();
        if (Kit.Button("Add to this stage", whyNot: arrived.ItemCount() > 0 ? null : "The code holds no items, only an environment."))
        {
            Bring(arrived, replacing: false);
            return;
        }

        ImGui.SameLine();
        if (Kit.Button("Discard"))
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
            ? bench.Apply(current => fresh with { Reach = current.Reach })
            : bench.Apply(current => current.Joined(fresh));
        if (!brought)
        {
            outcome = Workbench.OverTheLimit;
            return;
        }

        bench.Selection.Select(replacing ? [] : fresh.Ids());
        outcome = replacing ? "The stage was replaced. Undo brings the old one back." : "Added to the stage.";
        arrived = null;
    }
}
