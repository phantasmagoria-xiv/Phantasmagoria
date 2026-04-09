using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

internal sealed class TransformEditor(Workbench bench)
{
    private bool scaleEvenly = true;

    public void Draw(SelectionFacts facts)
    {
        using var grid = new PropertyGrid("transform");
        if (!grid.Shown)
        {
            return;
        }

        if (facts.IsSingle)
        {
            DrawOne(facts);
        }
        else
        {
            DrawSeveral();
        }
    }

    private void DrawOne(SelectionFacts facts)
    {
        if (bench.Selection.Selected is not { } id || bench.Scene.PlacementOf(id) is not { } placement)
        {
            return;
        }

        var position = placement.Position;
        PropertyGrid.Row("Position", "East-west, height, north-south. Drag, or Ctrl-click to type.");
        ImGui.DragFloat3("##position", ref position, 0.02f, 0f, 0f, "%.2f");
        var edited = placement with { Position = position };

        if (facts.CanTurn)
        {
            var orientation = Orientation.From(placement.Rotation);
            var degrees = new Vector3(orientation.Yaw, orientation.Pitch, orientation.Roll);
            PropertyGrid.Row("Rotation", "Turn, tilt and roll, in degrees.");
            if (ImGui.DragFloat3("##rotation", ref degrees, 0.5f, -180f, 180f, "%.1f°"))
            {
                edited = edited with { Rotation = new Orientation(degrees.X, degrees.Y, degrees.Z).ToQuaternion() };
            }
        }

        if (facts.CanScale)
        {
            edited = edited with { Scale = DrawScale(placement.Scale) };
        }

        if (edited != placement)
        {
            bench.Apply(scene => scene.Placed(id, edited), gesture: $"place {id}");
        }
    }

    private Vector3 DrawScale(Vector3 scale)
    {
        PropertyGrid.Row("Scale");
        var checkboxWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - checkboxWidth, 1f));
        if (scaleEvenly)
        {
            var size = scale.X;
            ImGui.DragFloat("##scale", ref size, 0.01f, 0.05f, 20f, "%.2f");
            scale = new Vector3(size);
        }
        else
        {
            ImGui.DragFloat3("##scale", ref scale, 0.01f, 0.05f, 20f, "%.2f");
        }

        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.Checkbox("##evenly", ref scaleEvenly);
        Kit.Tip("Scale evenly in every direction.");
        return scale;
    }

    private void DrawSeveral()
    {
        var selection = bench.Selection;
        var ids = selection.All;
        if (bench.Scene.CentreOf(ids) is not { } centre)
        {
            return;
        }

        var moved = centre;
        PropertyGrid.Row("Centre", "Moves every selected item.");
        ImGui.DragFloat3("##centre", ref moved, 0.02f, 0f, 0f, "%.2f");
        if (moved != centre)
        {
            var (chosen, offset) = (ids.ToHashSet(), moved - centre);
            bench.Apply(scene => scene.Moved(chosen, offset), gesture: $"move {selection.Changes}");
        }

        var degrees = 0f;
        PropertyGrid.Row("Turn together", "Drag to swing the whole selection about its centre.");
        if (ImGui.DragFloat("##turn", ref degrees, 0.5f, -180f, 180f, "drag to turn") && degrees != 0f)
        {
            var chosen = ids.ToHashSet();
            var turn = new Orientation(degrees, 0f, 0f).ToQuaternion();
            bench.Apply(scene => scene.Turned(chosen, centre, turn), gesture: $"turn {selection.Changes}");
        }
    }
}
