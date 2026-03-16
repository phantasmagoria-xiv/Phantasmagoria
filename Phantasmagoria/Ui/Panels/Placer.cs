using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The controls every asset browser ends with: how many, how far apart, and the ways to put them down.
internal sealed class Placer(Workbench bench, object owner, string plural, int largestBatch, float leastSpacing, float mostSpacing, float spacing, string addLabel = "Add at my feet")
{
    private int count = 1;
    private float spacing = spacing;

    public int Count => count;

    public float Spacing => spacing;

    public void Draw(string? chosen, string? whyNot, Action<Vector3> addAround, Func<Scene, Scene> withoutAll, int inTheScene)
    {
        using (var grid = new PropertyGrid("placing"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Count", "How many to put down at once, in a square.");
                ImGui.SliderInt("##count", ref count, 1, largestBatch);
                PropertyGrid.Row("Spacing", "How far apart they stand.");
                ImGui.SliderFloat("##spacing", ref spacing, leastSpacing, mostSpacing, "%.2f");
            }
        }

        count = Math.Clamp(count, 1, largestBatch);
        var whyNotPlace = whyNot ?? (chosen is null ? "Choose one first." : null);
        if (Kit.Button(addLabel, whyNot: whyNotPlace) && bench.PlayerPosition is { } feet)
        {
            addAround(feet);
        }

        ImGui.SameLine();
        var placing = bench.Placement.IsArmedBy(owner);
        if (Kit.Button(placing ? "Stop placing" : "Place by clicking", placing ? "Esc also stops." : "Click in the world to put it down; keep clicking for more.", whyNotPlace))
        {
            bench.TogglePlacing(new Brush(owner, chosen ?? plural, addAround));
        }

        if (Confirm.Button($"Remove all {plural}", $"All {inTheScene} {plural} on this stage will be removed. Undo brings them back.", "Remove them", whyNot: whyNot ?? (inTheScene == 0 ? $"There are no {plural} on this stage." : null)))
        {
            bench.Apply(withoutAll);
        }
    }
}
