using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Whole environments to wear at once: the starters that come with the plugin, and the presets saved from the inspector.
internal sealed class LookBrowser(Workbench bench, EnvironmentBoard board, LookStore store) : IStudioPanel, IHearsItsTab
{
    private const int LookNameLength = 48;

    private string lookName = string.Empty;
    private string? chosenLookName;
    private StarterLook? chosenStarter;

    public string Title => "Environment";

    public void TabWasClicked() => bench.LookAtTheWholeScene();

    // The library is asked each time, so a look saved again under the same name is the one used.
    private SavedLook? ChosenLook => chosenLookName is null ? null : store.Library.Looks.FirstOrDefault(look => IsChosen(look));

    private bool IsChosen(SavedLook look) => string.Equals(look.Name, chosenLookName, StringComparison.OrdinalIgnoreCase);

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
                DrawLooks(whyNot);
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
            ImGui.Spacing();
            DrawZones();
        }

        board.WriteChanges();
    }

    private void DrawLooks(string? whyNot)
    {
        Kit.Heading("Starters");
        foreach (var starter in StarterLooks.All)
        {
            if (ImGui.Selectable($"{starter.Name}##starter", starter == chosenStarter, ImGuiSelectableFlags.AllowDoubleClick))
            {
                (chosenStarter, chosenLookName) = (starter, null);
                bench.LookAtTheWholeScene();
                if (whyNot is null && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    board.Desk.Wear(starter.Channels);
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("Presets");
        if (store.Library.Looks.Count == 0)
        {
            Kit.MutedWrapped("None yet. Set up the environment in the inspector, then save it here as a preset with a name.");
        }

        foreach (var look in store.Library.Looks)
        {
            if (ImGui.Selectable($"{look.Name}##saved", IsChosen(look), ImGuiSelectableFlags.AllowDoubleClick))
            {
                (chosenLookName, chosenStarter, lookName) = (look.Name, null, look.Name);
                bench.LookAtTheWholeScene();
                if (whyNot is null && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    board.Desk.Wear(look.Look);
                }
            }
        }
    }

    private void DrawChosen(string? whyNot)
    {
        var chosenLook = ChosenLook;
        Kit.Heading(chosenStarter?.Name ?? chosenLook?.Name ?? "Nothing chosen");
        var whyNotWear = whyNot ?? (chosenStarter is null && chosenLook is null ? "Choose a starter or preset first." : null);
        if (Kit.Button("Use", "Uses this for the scene. A starter only changes its own groups. A preset changes all of them. You can also double-click one to use it.", whyNotWear))
        {
            bench.LookAtTheWholeScene();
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
        if (Confirm.Button("Delete preset", $"This deletes the preset {chosenLook?.Name}. You can't undo this. The scene keeps the look it has now.", "Delete it", whyNot: chosenLook is null ? "Choose a preset first. You can't delete the starters." : null)
            && chosenLook is not null)
        {
            store.Library.Remove(chosenLook.Name);
            store.Persist();
            chosenLookName = null;
        }

        if (Kit.Button("Copy from the game", "Fills the inspector's environment with what the game is showing here right now. It doesn't switch anything on.", whyNot))
        {
            bench.LookAtTheWholeScene();
            board.CopyTheRealWorld();
        }

        Kit.NextInRow(Kit.ButtonWidth("All on"));
        if (Kit.Button("All on", "Switch on every group.", whyNot))
        {
            bench.LookAtTheWholeScene();
            board.Desk.SwitchEveryLook(true);
        }

        Kit.NextInRow(Kit.ButtonWidth("All off"));
        if (Kit.Button("All off", "Everything off, time and weather too."))
        {
            bench.LookAtTheWholeScene();
            board.Desk.SwitchEverythingOff();
        }
    }

    private void DrawZones()
    {
        Kit.Heading("Zones");
        Kit.MutedWrapped($"A zone is a part of the stage with its own environment. Each guest sees it based on where they're standing, and it fades in as they walk into it. {bench.Scene.Zones.Count} of {SceneBudget.Zones} used.");
        var whyNot = bench.WhyNoZone;
        if (Kit.IconTextButton(FontAwesomeIcon.StreetView, "Add at my feet", null, whyNot))
        {
            bench.AddZoneAtMyFeet();
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.MousePointer, "Place in the world", "Click in the world to put a zone there.", whyNot))
        {
            bench.PlaceAZone();
        }
    }

    private void DrawSaving()
    {
        Kit.Heading("Save the current environment as a preset");
        var saveWidth = Kit.ButtonWidth("Save") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##look-name", "e.g. Blizzard", ref lookName, LookNameLength);
        ImGui.SameLine();
        if (Kit.Button("Save", "Saves every group's values as a preset. If a preset already has that name, it gets replaced.", lookName.Trim().Length == 0 ? "Give the preset a name." : null))
        {
            store.Library.Save(lookName, board.Desk.Draft);
            store.Persist();
            (chosenLookName, chosenStarter) = (lookName.Trim(), null);
            bench.LookAtTheWholeScene();
            bench.Say($"Saved the preset {lookName.Trim()}.");
        }
    }
}
