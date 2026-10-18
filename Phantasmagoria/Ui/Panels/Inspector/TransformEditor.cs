using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// Which rows of one item's transform are drawn: the Inspector draws them all, the card of the selection a few.
[Flags]
internal enum TransformRows
{
    Position = 1,
    Rotation = 2,
    Scale = 4,
    All = Position | Rotation | Scale,
}

internal sealed class TransformEditor(Workbench bench)
{
    private const float EvenWithin = 0.0005f;

    private bool scaleEvenly = true;
    private Guid? evenlyDecidedFor;

    public void Draw(SelectionFacts facts, TransformRows rows = TransformRows.All)
    {
        using var grid = new PropertyGrid("transform");
        if (!grid.Shown)
        {
            return;
        }

        if (facts.IsSingle)
        {
            DrawOne(facts, rows);
        }
        else
        {
            DrawSeveral();
        }
    }

    private void DrawOne(SelectionFacts facts, TransformRows rows)
    {
        if (bench.Selection.Selected is not { } id || bench.Scene.PlacementOf(id) is not { } placement)
        {
            return;
        }

        var edited = placement;
        if (rows.HasFlag(TransformRows.Position))
        {
            var position = placement.Position;
            PropertyGrid.Row("Position", "East-west, height, north-south. Ctrl-click to type.");
            ImGui.DragFloat3("##position", ref position, 0.02f, 0f, 0f, "%.2f");
            edited = placement with { Position = position };
        }

        if (rows.HasFlag(TransformRows.Rotation) && facts.CanTurn && facts.Zones + facts.Effects == 0)
        {
            var orientation = Orientation.From(placement.Rotation);
            var degrees = new Vector3(orientation.Yaw, orientation.Pitch, orientation.Roll);
            PropertyGrid.Row("Rotation", "Turn, tilt and roll, in degrees.");
            if (ImGui.DragFloat3("##rotation", ref degrees, 0.5f, -180f, 180f, "%.1f°"))
            {
                edited = edited with { Rotation = new Orientation(degrees.X, degrees.Y, degrees.Z).ToQuaternion() };
            }
        }

        if (rows.HasFlag(TransformRows.Scale) && facts.CanScale && facts.Zones + facts.Effects == 0)
        {
            edited = edited with { Scale = DrawScale(id, placement.Scale) };
        }

        if (edited != placement)
        {
            bench.Apply(scene => scene.Placed(id, edited), gesture: $"place {id}");
        }
    }

    // An item stretched more one way than another keeps its shape until its scale is dragged.
    private Vector3 DrawScale(Guid id, Vector3 scale)
    {
        if (evenlyDecidedFor != id)
        {
            (evenlyDecidedFor, scaleEvenly) = (id, MathF.Abs(scale.X - scale.Y) <= EvenWithin && MathF.Abs(scale.X - scale.Z) <= EvenWithin);
        }

        PropertyGrid.Row("Scale");
        var checkboxWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - checkboxWidth, 1f));
        if (scaleEvenly)
        {
            var size = scale.X;
            if (ImGui.DragFloat("##scale", ref size, 0.01f, 0.05f, 20f, "%.2f"))
            {
                scale = new Vector3(size);
            }
        }
        else
        {
            ImGui.DragFloat3("##scale", ref scale, 0.01f, 0.05f, 20f, "%.2f");
        }

        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.Checkbox("##evenly", ref scaleEvenly);
        Kit.Tip("Scale evenly. An uneven item evens out when next dragged.");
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
        PropertyGrid.Row("Turn together", "Turns the selection around its centre.");
        if (ImGui.DragFloat("##turn", ref degrees, 0.5f, -180f, 180f, "drag to turn") && degrees != 0f)
        {
            var chosen = ids.ToHashSet();
            var turn = new Orientation(degrees, 0f, 0f).ToQuaternion();
            bench.Apply(scene => scene.Turned(chosen, centre, turn), gesture: $"turn {selection.Changes}");
        }
    }
}
