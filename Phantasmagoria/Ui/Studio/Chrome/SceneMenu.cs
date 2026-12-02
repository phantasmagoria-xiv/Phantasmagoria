using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What is done to the stage as a whole: editing live and publishing, taking a snapshot of it, and opening a saved one.
// The dock's lighting tools keep a picker of environment looks of their own.
internal sealed class SceneMenu(Workbench bench, SharingControls sharing, LookShelf looks, SnapshotShelf snapshots)
{
    private const string SnapshotMenu = "snapshot";
    private const string Saved = "Saved";
    private const float SavedPickerWidth = 180f;
    private const float NarrowPickerWidth = 110f;

    private string snapshotName = string.Empty;

    public static float Width(bool roomy)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var shared = Kit.IconButtonWidth + spacing;
        return roomy
            ? shared
                + Kit.IconTextButtonWidth(FontAwesomeIcon.CloudUploadAlt, "Publish") + spacing
                + ImGui.CalcTextSize(Saved).X + spacing + Kit.Scaled(SavedPickerWidth) + spacing
                + Kit.IconTextButtonWidth(FontAwesomeIcon.Camera, "Snapshot")
            : shared + Kit.IconButtonWidth + spacing + Kit.Scaled(NarrowPickerWidth) + spacing + Kit.IconButtonWidth;
    }

    public void Draw(bool roomy)
    {
        DrawSharing(roomy);
        ImGui.SameLine();
        DrawSaved(roomy);
        ImGui.SameLine();
        DrawSnapshot(roomy);
    }

    public void DrawSharing(bool roomy)
    {
        sharing.DrawLiveToggle();
        ImGui.SameLine();
        sharing.DrawPublish(roomy);
    }

    // The saved stages of this house or anchor. Choosing one opens it.
    public void DrawSaved(bool roomy)
    {
        var whyNot = snapshots.WhyNot;
        if (roomy)
        {
            ImGui.AlignTextToFramePadding();
            Kit.Muted(Saved);
            ImGui.SameLine();
        }

        var worn = snapshots.WornName;
        var shown = worn ?? (bench.IsClosed ? "Closed" : bench.Scene.ItemCount() == 0 && bench.Scene.Environment.IsEmpty ? "Empty stage" : "Not saved");
        ImGui.SetNextItemWidth(Kit.Scaled(roomy ? SavedPickerWidth : NarrowPickerWidth));
        using (ImRaii.Disabled(whyNot is not null))
        using (var picker = ImRaii.Combo("##saved", shown, ImGuiComboFlags.HeightLarge))
        {
            if (picker)
            {
                DrawSavedStages(worn);
            }
        }

        Kit.Tip(whyNot ?? (bench.Site is null
            ? "Stages saved in this house. Choose one to open it."
            : "Stages saved on this anchor. Choose one to open it."));
    }

    public void DrawSnapshot(bool roomy)
    {
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Camera, "Snapshot", "Save this stage, to open later from Saved.", snapshots.WhyNot))
        {
            snapshotName = snapshots.WornName ?? snapshots.Library.NextName();
            ImGui.OpenPopup(SnapshotMenu);
        }

        DrawSnapshotMenu();
    }

    // The environment looks alone, for the dock's lighting tools: a starter or one of the host's own.
    public void DrawEnvironmentLook()
    {
        var whyNot = looks.WhyNot;
        var worn = looks.WornName;
        ImGui.SetNextItemWidth(Kit.Scaled(NarrowPickerWidth));
        using (ImRaii.Disabled(whyNot is not null))
        using (var picker = ImRaii.Combo("##look", worn ?? (bench.IsClosed ? "Closed" : bench.Scene.Environment.IsEmpty ? "Game default" : "Your own"), ImGuiComboFlags.HeightLarge))
        {
            if (picker)
            {
                DrawLookChoices(worn);
            }
        }

        Kit.Tip(whyNot ?? "Environment look: fog, sky, light and weather.");
    }

    private void DrawSavedStages(string? worn)
    {
        var library = snapshots.Library;
        if (library.Snapshots.Count == 0)
        {
            Kit.Muted("None saved here yet.");
            return;
        }

        foreach (var snapshot in library.Snapshots.ToArray())
        {
            using var id = ImRaii.PushId(snapshot.Name);
            if (Confirm.IconButton(FontAwesomeIcon.Trash, "Delete this saved stage", $"Delete {snapshot.Name} for good? The stage itself stays.", "Delete it"))
            {
                snapshots.Delete(snapshot);
            }

            ImGui.SameLine();
            if (ImGui.Selectable(snapshot.Name, snapshot.Name == worn))
            {
                snapshots.Open(snapshot);
            }

            Kit.Tip(TipFor(snapshot));
        }
    }

    private string TipFor(SceneSnapshot snapshot)
    {
        var off = snapshot.LeftOffBy(bench.Site);
        var leftOff = off > 0 ? $" {off} off this anchor would be left out." : string.Empty;
        return $"Replaces what's here: {snapshot.Scene.ItemCount()} items, {snapshot.Scene.Cues.Count} cues.{leftOff}";
    }

    private void DrawLookChoices(string? worn)
    {
        Kit.Heading("Your looks");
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
        Kit.Heading("Save this stage");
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
            ? "Replaces the saved stage of this name."
            : "Keeps everything, cues and folders included.");
        if ((saved || entered) && whyNotSaved is null)
        {
            snapshots.Save(snapshotName);
            ImGui.CloseCurrentPopup();
        }
    }
}
