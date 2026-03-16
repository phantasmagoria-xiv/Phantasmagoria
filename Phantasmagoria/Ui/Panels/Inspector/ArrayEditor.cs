using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// Repeats the one selected item in a line, a ring or a grid, showing in the world where the copies will go.
internal sealed class ArrayEditor(Workbench bench, IGameGui gameGui)
{
    private const int LargestFurnishingArray = 200;
    private static readonly string[] ShapeNames = Enum.GetNames<ArrayShape>();

    private ArrayPlan plan = ArrayPlan.Default;
    private (ArrayPlan Plan, Placement First) spotsFor;
    private Placement[] spots = [];

    public void Draw(SelectionFacts facts)
    {
        if (bench.Selection.Selected is not { } id || bench.Scene.PlacementOf(id) is not { } placement)
        {
            return;
        }

        var kind = facts.Lights == 1 ? OutlineKind.Light : facts.Effects == 1 ? OutlineKind.Effect : OutlineKind.Furnishing;
        var most = StudioEdits.MostInAnArrayOf(kind, LargestFurnishingArray);
        var (shape, count, spacing, radius, heading, turns) = plan;
        var shapeIndex = (int)shape;
        count = Math.Clamp(count, 2, most);

        using (var grid = new PropertyGrid("array"))
        {
            if (!grid.Shown)
            {
                return;
            }

            PropertyGrid.Row("Shape");
            ImGui.Combo("##shape", ref shapeIndex, ShapeNames, ShapeNames.Length);
            PropertyGrid.Row("Count", "How many there will be, counting this one.");
            ImGui.SliderInt("##count", ref count, 2, most);
            if ((ArrayShape)shapeIndex == ArrayShape.Circle)
            {
                PropertyGrid.Row("Radius");
                ImGui.SliderFloat("##radius", ref radius, 0.3f, 20f, "%.2f");
                PropertyGrid.Row("Face along", "Turn each copy with the ring.");
                ImGui.Checkbox("##turns", ref turns);
            }
            else
            {
                PropertyGrid.Row("Spacing");
                ImGui.SliderFloat("##spacing", ref spacing, 0.2f, 6f, "%.2f");
            }

            PropertyGrid.Row("Heading", "Direction it runs, in degrees.");
            ImGui.SliderFloat("##heading", ref heading, -180f, 180f, "%.0f°");
        }

        plan = new ArrayPlan((ArrayShape)shapeIndex, count, spacing, radius, heading, turns);
        if (spotsFor != (plan, placement))
        {
            spotsFor = (plan, placement);
            spots = [.. plan.SpotsFrom(placement)];
        }

        MarkSpots();
        if (Kit.Button("Make array", "The rings in the world show where the copies will go."))
        {
            var copies = spots.Select(spot => (Id: Guid.NewGuid(), Spot: spot)).ToArray();
            if (bench.Apply(scene => scene.WithCopiesAt(id, copies)))
            {
                bench.Selection.Select([.. copies.Select(copy => copy.Id), id]);
            }
        }
    }

    private void MarkSpots()
    {
        var canvas = ImGui.GetBackgroundDrawList();
        var colour = Palette.Packed(Palette.Accent);
        foreach (var spot in spots)
        {
            if (gameGui.WorldToScreen(spot.Position, out var onScreen))
            {
                canvas.AddCircle(onScreen, Kit.Scaled(5f), colour, 12, 1.5f);
            }
        }
    }
}
