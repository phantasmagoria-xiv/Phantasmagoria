using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Whole environments to wear at once: the starters that come with the plugin, and the looks saved from the inspector.
internal sealed class LookBrowser(Workbench bench, EnvironmentBoard board, LookStore store) : IStudioPanel
{
    private const int LookNameLength = 48;

    private string lookName = string.Empty;
    private SavedLook? chosenLook;
    private StarterLook? chosenStarter;

    public string Title => "Looks";

    public FontAwesomeIcon Icon => FontAwesomeIcon.CloudSun;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        if (board.IsHeldElsewhere)
        {
            Kit.Notice(FontAwesomeIcon.Lock, "The environment is held elsewhere right now.", Palette.Caution);
            return;
        }

        var whyNot = bench.WhyNoEditing(CapabilityId.EnvironmentOverride);
        if (whyNot is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNot, Palette.Caution);
        }

        board.FollowTheScene();
        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("looks", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawLooks();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using (ImRaii.Group())
        {
            DrawChosen(whyNot);
            ImGui.Spacing();
            DrawSaving();
        }

        board.WriteChanges();
    }

    private void DrawLooks()
    {
        Kit.Heading("Starters");
        foreach (var starter in StarterLooks.All)
        {
            if (ImGui.Selectable($"{starter.Name}##starter", starter == chosenStarter, ImGuiSelectableFlags.AllowDoubleClick))
            {
                (chosenStarter, chosenLook) = (starter, null);
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    board.Desk.Wear(starter.Channels);
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("Saved");
        if (store.Library.Looks.Count == 0)
        {
            Kit.MutedWrapped("None yet. Tune the environment in the inspector, then save it here under a name.");
        }

        foreach (var look in store.Library.Looks)
        {
            if (ImGui.Selectable($"{look.Name}##saved", look == chosenLook, ImGuiSelectableFlags.AllowDoubleClick))
            {
                (chosenLook, chosenStarter, lookName) = (look, null, look.Name);
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    board.Desk.Wear(look.Look);
                }
            }
        }
    }

    private void DrawChosen(string? whyNot)
    {
        Kit.Heading(chosenStarter?.Name ?? chosenLook?.Name ?? "No look chosen");
        var whyNotWear = whyNot ?? (chosenStarter is null && chosenLook is null ? "Choose a look first." : null);
        if (Kit.Button("Wear", "Put this look on the stage. A starter sets only its own groups; a saved look sets them all. Double-clicking a look wears it too.", whyNotWear))
        {
            if (chosenStarter is not null)
            {
                board.Desk.Wear(chosenStarter.Channels);
            }
            else if (chosenLook is not null)
            {
                board.Desk.Wear(chosenLook.Look);
            }
        }

        ImGui.SameLine();
        if (Confirm.Button("Delete look", $"The saved look {chosenLook?.Name} will be deleted. This cannot be undone; the stage keeps what it wears.", "Delete it", whyNot: chosenLook is null ? "Choose a saved look first. Starters cannot be deleted." : null)
            && chosenLook is not null)
        {
            store.Library.Remove(chosenLook.Name);
            store.Persist();
            chosenLook = null;
        }

        if (Kit.Button("Copy the real world", "Fill the inspector's environment with what the game shows here now. Nothing is switched on.", whyNot))
        {
            board.CopyTheRealWorld();
        }

        Kit.NextInRow(Kit.ButtonWidth("All on"));
        if (Kit.Button("All on", "Switch on every look group.", whyNot))
        {
            board.Desk.SwitchEveryLook(true);
        }

        Kit.NextInRow(Kit.ButtonWidth("All off"));
        if (Kit.Button("All off", "Switch everything off, time and weather too: the game's own environment shows."))
        {
            board.Desk.SwitchEverythingOff();
        }
    }

    private void DrawSaving()
    {
        Kit.Heading("Save what the inspector shows");
        var saveWidth = Kit.ButtonWidth("Save") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##look-name", "e.g. Blizzard", ref lookName, LookNameLength);
        ImGui.SameLine();
        if (Kit.Button("Save", "Save every group's values as a look. A look of the same name is replaced.", lookName.Trim().Length == 0 ? "Give the look a name." : null))
        {
            store.Library.Save(lookName, board.Desk.Draft);
            store.Persist();
            chosenLook = store.Library.Looks.FirstOrDefault(look => string.Equals(look.Name, lookName.Trim(), StringComparison.OrdinalIgnoreCase));
            chosenStarter = null;
            bench.Say($"Saved the look {lookName.Trim()}.");
        }
    }
}
