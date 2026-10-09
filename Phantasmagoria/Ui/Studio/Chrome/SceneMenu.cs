using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What is done to the scene as a whole: editing live and publishing, the look it wears, and its snapshots.
internal sealed class SceneMenu(Workbench bench, SharingControls sharing, LookShelf looks, SnapshotShelf snapshots)
{
    private const string SnapshotMenu = "snapshot";
    private const float LookPickerWidth = 180f;
    private const float NarrowLookPickerWidth = 110f;

    private string snapshotName = string.Empty;

    public static float Width(bool roomy)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var shared = Kit.IconButtonWidth + spacing;
        return roomy
            ? shared
                + Kit.IconTextButtonWidth(FontAwesomeIcon.CloudUploadAlt, "Publish") + spacing
                + ImGui.CalcTextSize("Look").X + spacing + Kit.Scaled(LookPickerWidth) + spacing
                + Kit.IconTextButtonWidth(FontAwesomeIcon.Camera, "Snapshot")
            : shared + Kit.IconButtonWidth + spacing + Kit.Scaled(NarrowLookPickerWidth) + spacing + Kit.IconButtonWidth;
    }

    public void Draw(bool roomy)
    {
        DrawSharing(roomy);
        ImGui.SameLine();
        DrawLook(roomy);
        ImGui.SameLine();
        DrawSnapshots(roomy);
    }

    public void DrawSharing(bool roomy)
    {
        sharing.DrawLiveToggle();
        ImGui.SameLine();
        sharing.DrawPublish(roomy);
    }

    public void DrawLook(bool roomy)
    {
        var whyNot = looks.WhyNot;
        if (roomy)
        {
            ImGui.AlignTextToFramePadding();
            Kit.Muted("Look");
            ImGui.SameLine();
        }

        var worn = looks.WornName;
        ImGui.SetNextItemWidth(Kit.Scaled(roomy ? LookPickerWidth : NarrowLookPickerWidth));
        using (ImRaii.Disabled(whyNot is not null))
        using (var picker = ImRaii.Combo("##look", worn ?? (bench.IsClosed ? "Closed" : bench.Scene.Environment.IsEmpty ? "Game default" : "Your own"), ImGuiComboFlags.HeightLarge))
        {
            if (picker)
            {
                DrawLookChoices(worn);
            }
        }

        Kit.Tip(whyNot ?? "The scene's look: fog, sky, light and weather. Choose one of your looks or a starter to use it.");
    }

    public void DrawSnapshots(bool roomy)
    {
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Camera, "Snapshot", "Save the whole scene to come back to later, or restore a saved one. One of your environment looks keeps only the environment.", snapshots.WhyNot))
        {
            snapshotName = snapshots.Library.NextName();
            ImGui.OpenPopup(SnapshotMenu);
        }

        DrawSnapshotMenu();
    }

    private void DrawLookChoices(string? worn)
    {
        Kit.Heading("Your looks: environment only");
        if (looks.Saved.Count == 0)
        {
            Kit.Muted("None yet. Save one in the Environment panel.");
        }

        foreach (var look in looks.Saved)
        {
            if (ImGui.Selectable($"{look.Name}##saved", look.Name == worn))
            {
                looks.Wear(look);
            }
        }

        ImGui.Spacing();
        Kit.Heading("Starters");
        foreach (var starter in StarterLooks.All)
        {
            if (ImGui.Selectable($"{starter.Name}##starter"))
            {
                looks.Wear(starter);
            }
        }
    }

    private void DrawSnapshotMenu()
    {
        using var menu = ImRaii.Popup(SnapshotMenu);
        if (!menu)
        {
            return;
        }

        var library = snapshots.Library;
        Kit.Heading("Save a snapshot of the whole scene");
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(Kit.Scaled(220f));
        var entered = ImGui.InputTextWithHint("##snapshot-name", "a name, e.g. Friday night", ref snapshotName, SceneSnapshot.LongestName, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        var whyNotSaved = library.WhyNotSaved(snapshotName);
        var replaces = whyNotSaved is null && library.Named(snapshotName) is not null;
        ImGui.SameLine();
        var saved = Kit.Button(replaces ? "Replace" : "Save", whyNot: whyNotSaved);
        Kit.Muted(replaces
            ? "There's already a snapshot with this name. Saving replaces it."
            : "Keeps everything: items, lights, effects, environment, cues and tempo.");
        if ((saved || entered) && whyNotSaved is null)
        {
            snapshots.Save(snapshotName);
            ImGui.CloseCurrentPopup();
        }

        ImGui.Spacing();
        Kit.Heading("Restore a snapshot");
        if (library.Snapshots.Count == 0)
        {
            Kit.Muted("None saved for this scene yet.");
        }

        foreach (var snapshot in library.Snapshots.ToArray())
        {
            using var id = ImRaii.PushId(snapshot.Name);
            if (Confirm.IconButton(FontAwesomeIcon.Trash, "Delete this snapshot", $"This deletes the snapshot {snapshot.Name}. You can't undo this. The scene itself stays as it is.", "Delete it"))
            {
                snapshots.Delete(snapshot);
            }

            ImGui.SameLine();
            if (ImGui.Selectable(snapshot.Name))
            {
                snapshots.Restore(snapshot);
            }

            Kit.Tip($"Replace the scene with this snapshot: {snapshot.Scene.ItemCount()} items and {snapshot.Scene.Cues.Count} cues. Undo brings back what's here now.");
        }
    }
}
