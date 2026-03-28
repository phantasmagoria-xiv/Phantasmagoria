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

    private void DrawArranging(string? whyNot)
    {
        var movable = bench.Selection.Movable.Count;
        var fewerThanTwo = whyNot ?? (movable < 2 ? "Select two or more items that are not locked." : null);
        var fewerThanThree = whyNot ?? (movable < 3 ? "Select three or more items that are not locked." : null);
        var none = whyNot ?? (movable == 0 ? "Select something that is not locked." : null);

        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.GripLinesVertical, "Align on X: every selected item takes the first-selected item's place from side to side", fewerThanTwo))
        {
            bench.AlignSelection(AlignAxis.X);
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.GripLines, "Align on Z: every selected item takes the first-selected item's place from front to back", fewerThanTwo))
        {
            bench.AlignSelection(AlignAxis.Z);
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.EllipsisH, "Distribute: space the selected items evenly between the two furthest apart", fewerThanThree))
        {
            bench.DistributeSelection();
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        var dropTip = movable == 1
            ? "Drop to the floor: sets the item down at the height you are standing at"
            : "Drop to the floor: sets every selected item down at the height of the lowest of them";
        if (Kit.IconButton(FontAwesomeIcon.LevelDownAlt, dropTip, none))
        {
            bench.DropSelection();
        }

        DrawSnapping();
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
        if (Kit.IconButton(FontAwesomeIcon.CaretDown, "Choose the snapping steps. The turn step is also how far Ctrl+scroll turns what is being placed.", bare: true))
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

    private static float? StepCombo(string name, IReadOnlyList<float> steps, float current, string format)
    {
        ImGui.AlignTextToFramePadding();
        Kit.Muted(name);
        ImGui.SameLine(Kit.Scaled(64f));
        ImGui.SetNextItemWidth(Kit.Scaled(90f));
        using var combo = ImRaii.Combo($"##{name}", current.ToString(format));
        if (!combo)
        {
            return null;
        }

        float? chosen = null;
        foreach (var step in steps)
        {
            if (ImGui.Selectable(step.ToString(format), step == current))
            {
                chosen = step;
            }
        }

        return chosen;
    }

    private void DrawShowControls()
    {
        var whyNotRelease = master.WhyNotRelease;
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Stop, "Stop all"));
        if (Kit.IconTextButton(FontAwesomeIcon.Stop, "Stop all", "Cut straight back to the stage as it is dressed, for everyone.", whyNotRelease, colour: Palette.Base, fill: Palette.Bad))
        {
            master.StopAll();
        }

        var isDark = master.IsDark;
        var label = isDark ? "Lights up" : "Blackout";
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, label));
        if (Kit.IconTextButton(isDark ? FontAwesomeIcon.Sun : FontAwesomeIcon.Moon, label, ShowMaster.BlackoutTip(isDark), master.WhyNoBlackout, fill: Palette.Faded(isDark ? Palette.Caution : Palette.Bad, 0.5f)))
        {
            master.BlackoutOrLightsUp();
        }

        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base"));
        if (Kit.IconTextButton(FontAwesomeIcon.History, "Reset to base", $"Every cue lets go, and the stage fades back to how it is dressed over {master.FadeSeconds:0.0} s. The fade is set on the cue pad.", whyNotRelease))
        {
            master.ResetToBase();
        }
    }

    private void DrawRightHandSide()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var shared = Kit.IconButtonWidth + spacing;
        var roomyWidth = shared
            + Kit.IconTextButtonWidth(FontAwesomeIcon.CloudUploadAlt, "Publish") + spacing
            + ImGui.CalcTextSize("Look").X + spacing + Kit.Scaled(LookPickerWidth) + spacing
            + Kit.IconTextButtonWidth(FontAwesomeIcon.Camera, "Snapshot");
        var tightWidth = shared + Kit.IconButtonWidth + spacing + Kit.Scaled(NarrowLookPickerWidth) + spacing + Kit.IconButtonWidth;

        ImGui.SameLine();
        var room = ImGui.GetContentRegionAvail().X;
        var roomy = room >= roomyWidth;
        var width = roomy ? roomyWidth : tightWidth;
        if (room >= width)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - width);
        }
        else
        {
            ImGui.NewLine();
            roomy = ImGui.GetContentRegionAvail().X >= roomyWidth;
        }

        sharing.DrawLiveToggle();
        ImGui.SameLine();
        sharing.DrawPublish(roomy);
        ImGui.SameLine();
        DrawLooks(roomy);
    }

    private void DrawLooks(bool roomy)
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
        using (var picker = ImRaii.Combo("##look", worn ?? (bench.IsClosed ? "Closed" : bench.Scene.Environment.IsEmpty ? "The real world" : "Unsaved look"), ImGuiComboFlags.HeightLarge))
        {
            if (picker)
            {
                DrawLookChoices(worn);
            }
        }

        Kit.Tip(whyNot ?? "The look the stage wears: its fog, sky, light and weather. Choose a saved look or a starter to put it on.");
        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Camera, "Snapshot", "Save the stage's environment as it stands as a new look, to switch back to from here.", whyNot))
        {
            snapshotName = looks.NextSnapshotName();
            ImGui.OpenPopup(SnapshotMenu);
        }

        DrawSnapshotMenu();
    }

    private void DrawLookChoices(string? worn)
    {
        Kit.Heading("Saved");
        if (looks.Saved.Count == 0)
        {
            Kit.Muted("None yet. Snapshot saves the first.");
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

        Kit.Heading("Save this look");
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(Kit.Scaled(220f));
        var entered = ImGui.InputTextWithHint("##snapshot-name", "a name, e.g. Friday haze", ref snapshotName, LookNameLength, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        var name = snapshotName.Trim();
        var replaces = looks.Saved.Any(look => string.Equals(look.Name, name, StringComparison.OrdinalIgnoreCase));
        ImGui.SameLine();
        var saved = Kit.Button(replaces ? "Replace" : "Save", whyNot: name.Length == 0 ? "Give the look a name." : null);
        Kit.Muted(replaces ? "A look of this name exists and will be replaced." : "Saves the environment only; lights and furnishings go in prefabs.");
        if ((saved || entered) && name.Length > 0)
        {
            looks.Snapshot(name);
            ImGui.CloseCurrentPopup();
        }
    }
}
