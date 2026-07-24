using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// A whole stage as text: to keep in a file, or to hand to another host.
internal sealed class ShareCodePanel(Workbench bench, FurnishingCatalogue catalogue, ShareFileStore files, LanternLink lantern) : IStudioPanel
{
    private readonly WorkshopLayoutBrowser workshop = new(lantern, WorkshopLayouts.Scene);
    private readonly WorkshopLayoutSharer sharer = new(lantern, WorkshopLayouts.Scene);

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

        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Scenes from the workshop"))
        {
            workshop.Draw("Open", (item, document) => Take(TableauWire.FromBytes(document) is { } scene
                ? new ShareCodeReading(scene, null)
                : new ShareCodeReading(null, $"{item.Name} couldn't be read. It might be from a newer version of the plugin.")));
        }

        if (ImGui.CollapsingHeader("Share this scene in the workshop"))
        {
            var empty = bench.Scene.IsEmpty ? "The scene is empty." : null;
            sharer.Draw(string.Empty, empty is null ? WorkshopLayouts.ShareableOf(bench.Scene) : null, empty);
        }
    }

    private void DrawExport()
    {
        Kit.Heading("Export this scene");
        var empty = bench.Scene.IsEmpty ? "The scene is empty." : null;
        if (Kit.IconTextButton(FontAwesomeIcon.Copy, "Copy share code", "Copies the whole scene as text.", empty) && ShareCode.Of(bench.Scene) is { } code)
        {
            ImGui.SetClipboardText(code);
            outcome = $"Copied ({code.Length} characters).";
        }

        var saveWidth = Kit.ButtonWidth("Save to file") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##file-name", "file name", ref fileName, ShareFileStore.LongestName);
        var name = ShareFileStore.NameFrom(fileName);
        ImGui.SameLine();
        if (Kit.Button("Save to file", "Saves the code on this computer.", empty ?? (name is null ? "Type a name without slashes or special characters." : null))
            && name is not null
            && ShareCode.Of(bench.Scene) is { } saved)
        {
            outcome = files.Save(name, saved) ? $"Saved {name}." : $"Couldn't save {name}.";
            fileNames = null;
        }
    }

    private void DrawImport()
    {
        Kit.Heading("Import into this scene");
        if (Kit.IconTextButton(FontAwesomeIcon.Paste, "Paste share code", "Reads a share code from the clipboard. Nothing changes until you decide what to do with it."))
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
        if (Kit.Button("Load", "Reads the chosen file. Nothing changes until you decide what to do with it.", chosenFile is null ? "Choose a saved code first." : null) && chosenFile is not null)
        {
            if (files.Load(chosenFile) is { } text)
            {
                Take(ShareCode.Read(text));
            }
            else
            {
                outcome = $"Couldn't read {chosenFile}.";
            }
        }

        if (arrived is null)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextWrapped($"Read: {Counted.Of(arrived.Furnishings.Count, "furnishing")}, {Counted.Of(arrived.Lights.Count, "light")}, {Counted.Of(arrived.Effects.Count, "effect")}{(arrived.Environment.IsEmpty ? string.Empty : ", and an environment")}.");
        if (Confirm.Button("Replace this scene", "Replaces everything in the scene, cues and tempo included.", "Replace it"))
        {
            Bring(arrived, replacing: true);
            return;
        }

        ImGui.SameLine();
        if (Kit.Button("Add to this scene", whyNot: arrived.ItemCount() > 0 ? null : "No items, only an environment."))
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
        outcome = keptOut == 0 ? null : $"Left out {Counted.Of(keptOut, "unplaceable furnishing")}.";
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
        outcome = replacing ? "Scene replaced." : "Added to the scene.";
        arrived = null;
    }
}
