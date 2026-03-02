using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

internal sealed class Toolbar(
    Workbench bench,
    TableauSharing sharing,
    LanternLink link,
    PanicLatch panic,
    CrashMarker crashMarker,
    Action openSettings,
    Action openPlaybill)
{
    private const string SharingMenu = "sharing";
    private const string SnapMenu = "snapping";
    private const string RestoreLabel = "Restore the real world";
    private const string AllowLabel = "Allow scenes again";

    public void Draw()
    {
        DrawHistory();
        Kit.RowDivider();
        DrawTools();
        Kit.RowDivider();
        DrawSnapping();
        DrawRightHandSide();
        DrawSharingMenu();
    }

    private void DrawHistory()
    {
        if (Kit.IconButton(FontAwesomeIcon.Undo, Shortcuts.WithShortcut("Undo", StudioCommand.Undo), bench.Editor.CanUndo ? null : "Nothing to undo."))
        {
            bench.Undo();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Redo, Shortcuts.WithShortcut("Redo", StudioCommand.Redo), bench.Editor.CanRedo ? null : "Nothing to redo."))
        {
            bench.Redo();
        }
    }

    private void DrawTools()
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.MousePointer, "Select: no handle is shown in the world", lit: !selection.GizmoShown))
        {
            selection.GizmoShown = false;
        }

        DrawGizmoTool(FontAwesomeIcon.ArrowsAlt, "Move the selection with a handle in the world", GizmoAction.Move);
        DrawGizmoTool(FontAwesomeIcon.SyncAlt, "Turn the selection with a handle in the world", GizmoAction.Turn);
        DrawGizmoTool(FontAwesomeIcon.ExpandArrowsAlt, "Scale a furnishing with a handle in the world", GizmoAction.Scale);

        Kit.NextInRow(Kit.IconButtonWidth);
        var placing = bench.Brush is { } brush && bench.Placement.IsArmedBy(brush.Owner);
        var placeTip = placing ? $"Stop placing {bench.Brush?.Label} (Esc)" : bench.Brush is null ? "Place by clicking in the world" : $"Place {bench.Brush.Label} by clicking in the world";
        if (Kit.IconButton(FontAwesomeIcon.Crosshairs, placeTip, bench.Brush is null ? "Choose something in a browser first." : null, lit: placing))
        {
            if (placing)
            {
                bench.Placement.Disarm();
            }
            else
            {
                bench.ArmBrush();
            }
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        var tip = selection.AlongWorldAxes ? "World axes. Click for the item's own." : "Item's own axes. Click for world axes.";
        if (Kit.IconButton(FontAwesomeIcon.Globe, tip, lit: selection.AlongWorldAxes))
        {
            selection.AlongWorldAxes = !selection.AlongWorldAxes;
        }
    }

    private void DrawGizmoTool(FontAwesomeIcon icon, string tip, GizmoAction action)
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(icon, tip, lit: selection.GizmoShown && selection.Action == action))
        {
            (selection.GizmoShown, selection.Action) = (true, action);
        }
    }

    private void DrawSnapping()
    {
        var snapping = bench.Layouts.Layout.Snapping;
        Kit.NextInRow(Kit.IconButtonWidth * 2f);
        var summary = $"move {snapping.MoveStep:0.##}, turn {snapping.TurnDegrees:0}°, scale {snapping.ScaleStep:0.##}";
        if (Kit.IconButton(FontAwesomeIcon.Magnet, snapping.IsOn ? $"Snapping on ({summary})" : $"Snapping off ({summary})", lit: snapping.IsOn))
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { IsOn = !snapping.IsOn } });
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(FontAwesomeIcon.CaretDown, "Choose the snapping steps", bare: true))
        {
            ImGui.OpenPopup(SnapMenu);
        }

        using var menu = ImRaii.Popup(SnapMenu);
        if (!menu)
        {
            return;
        }

        Kit.Heading("Snapping steps");
        if (StepCombo("Move", Snapping.MoveSteps, snapping.MoveStep, "0.##") is { } move)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { MoveStep = move } });
        }

        if (StepCombo("Turn", Snapping.TurnSteps, snapping.TurnDegrees, "0°") is { } turn)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { TurnDegrees = turn } });
        }

        if (StepCombo("Scale", Snapping.ScaleSteps, snapping.ScaleStep, "0.##") is { } scale)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { ScaleStep = scale } });
        }
    }
}
