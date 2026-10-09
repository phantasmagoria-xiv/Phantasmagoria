using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Which handle shows in the world, whose axes it follows, and the snapping with its steps.
internal sealed class HandleTools(Workbench bench)
{
    private const string SnapMenu = "snapping";

    public void Draw(ChromeRoom room)
    {
        var selection = bench.Selection;
        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.MousePointer, "Select, no handle", lit: !selection.GizmoShown))
        {
            selection.GizmoShown = false;
        }

        DrawHandle(room, FontAwesomeIcon.ArrowsAlt, "Move handle", GizmoAction.Move);
        DrawHandle(room, FontAwesomeIcon.SyncAlt, "Turn handle", GizmoAction.Turn);
        DrawHandle(room, FontAwesomeIcon.ExpandArrowsAlt, "Scale handle", GizmoAction.Scale);

        room.Next(Kit.IconButtonWidth);
        var tip = selection.AlongWorldAxes ? "World axes. Click for the item's own." : "Item's own axes. Click for world axes.";
        if (Kit.IconButton(FontAwesomeIcon.Globe, tip, lit: selection.AlongWorldAxes))
        {
            selection.AlongWorldAxes = !selection.AlongWorldAxes;
        }
    }

    public void DrawSnapping(ChromeRoom room)
    {
        var snapping = bench.Layouts.Layout.Snapping;
        room.Next(Kit.IconButtonWidth * 2f);
        var summary = $"move {snapping.MoveStep:0.##}, turn {snapping.TurnDegrees:0}°, scale {snapping.ScaleStep:0.##}";
        if (Kit.IconButton(FontAwesomeIcon.Magnet, snapping.IsOn ? $"Snapping on ({summary})" : $"Snapping off ({summary})", lit: snapping.IsOn))
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { IsOn = !snapping.IsOn } });
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(FontAwesomeIcon.CaretDown, "Snapping steps (the turn step also sets Ctrl+scroll)", bare: true))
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

    private void DrawHandle(ChromeRoom room, FontAwesomeIcon icon, string tip, GizmoAction action)
    {
        var selection = bench.Selection;
        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(icon, tip, lit: selection.GizmoShown && selection.Action == action))
        {
            (selection.GizmoShown, selection.Action) = (true, action);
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
}
