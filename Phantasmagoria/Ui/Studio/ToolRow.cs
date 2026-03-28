using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The studio's second row: history, the handles, placing, lining things up, and on the right publishing and the stage's look.
// In the Perform workspace the tools for building give way to the controls that bring the whole stage back.
internal sealed class ToolRow(Workbench bench, SharingControls sharing, LookShelf looks, ShowMaster master)
{
    private const string SnapMenu = "snapping";
    private const string SnapshotMenu = "snapshot";
    private const int LookNameLength = 48;
    private const float LookPickerWidth = 180f;
    private const float NarrowLookPickerWidth = 110f;

    private string snapshotName = string.Empty;

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing();
        DrawHistory(whyNot);
        Kit.RowDivider();
        if (bench.Workspace == Workspace.Perform)
        {
            DrawShowControls();
        }
        else
        {
            DrawHandles();
            Kit.RowDivider();
            DrawPlace(whyNot);
            Kit.RowDivider();
            DrawArranging(whyNot);
        }

        DrawRightHandSide();
    }

    private void DrawHistory(string? whyNot)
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

    private void DrawHandles()
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.MousePointer, "Select: no handle is shown in the world", lit: !selection.GizmoShown))
        {
            selection.GizmoShown = false;
        }

        DrawHandle(FontAwesomeIcon.ArrowsAlt, "Move the selection with a handle in the world", GizmoAction.Move);
        DrawHandle(FontAwesomeIcon.SyncAlt, "Turn the selection with a handle in the world", GizmoAction.Turn);
        DrawHandle(FontAwesomeIcon.ExpandArrowsAlt, "Scale a furnishing with a handle in the world", GizmoAction.Scale);

        Kit.NextInRow(Kit.IconButtonWidth);
        var tip = selection.AlongWorldAxes ? "World axes. Click for the item's own." : "Item's own axes. Click for world axes.";
        if (Kit.IconButton(FontAwesomeIcon.Globe, tip, lit: selection.AlongWorldAxes))
        {
            selection.AlongWorldAxes = !selection.AlongWorldAxes;
        }
    }

    private void DrawHandle(FontAwesomeIcon icon, string tip, GizmoAction action)
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(icon, tip, lit: selection.GizmoShown && selection.Action == action))
        {
            (selection.GizmoShown, selection.Action) = (true, action);
        }
    }

    private void DrawPlace(string? whyNot)
    {
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Crosshairs, "Place"));
        if (bench.Placement.IsArmed)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", $"Placing {bench.Placement.Label}. Click to stop (Esc).", colour: Palette.Accent, fill: Palette.Faded(Palette.Accent, 0.3f)))
            {
                bench.StopPlacing();
            }
        }
        else if (bench.Brush is { } brush)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", Shortcuts.WithShortcut($"Place {brush.Label} again: click in the world to set it down", StudioCommand.PlaceAgain), whyNot))
            {
                bench.PlaceAgain();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", "Choose what to place: opens the furnishings. Click any entry there and it goes on the pointer.", whyNot))
        {
            bench.ShowPanel(Workspaces.Furnishings);
        }
    }
}
