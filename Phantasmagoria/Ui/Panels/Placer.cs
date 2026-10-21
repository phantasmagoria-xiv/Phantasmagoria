using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The controls every asset browser ends with. Choosing an entry already puts it on the pointer. These are for more at once, and for the other ways to put it down.
// A panel whose brush carries more than a name says how to make it, so placing from here matches picking an entry.
internal sealed class Placer(
    Workbench bench,
    object owner,
    string plural,
    int largestBatch,
    float leastSpacing,
    float mostSpacing,
    float spacing,
    string addLabel = "Add at my feet",
    Func<Scene, string?>? whyNoRoom = null,
    Func<string, Brush>? brushFor = null,
    string? one = null)
{
    private int count = 1;
    private float spacing = spacing;

    public int Count => count;

    public float Spacing => spacing;

    public void Draw(string? chosen, string? whyNot, Action<Vector3, float> addAround, Func<Scene, Scene> withoutAll, int inTheScene)
    {
        using (var grid = new PropertyGrid("placing"))
        {
            if (grid.Shown && largestBatch > 1)
            {
                PropertyGrid.Row("Count", "Placed at once, in a square.");
                ImGui.SliderInt("##count", ref count, 1, largestBatch);
                PropertyGrid.Row("Spacing");
                ImGui.SliderFloat("##spacing", ref spacing, leastSpacing, mostSpacing, "%.2f");
            }
        }

        count = Math.Clamp(count, 1, largestBatch);
        var whyNotPlace = whyNot ?? (chosen is null ? "Choose one first." : null);
        if (Kit.Button(addLabel, whyNot: whyNotPlace) && bench.PlayerPosition is { } feet)
        {
            bench.Drafting(owner, () => addAround(feet, 0f));
        }

        Kit.NextInRow(Kit.ButtonWidth("Place in the world"));
        if (bench.Placement.IsArmedBy(owner))

        {
            if (Kit.Button("Stop placing", "Or right-click, or press Esc."))
            {
                bench.StopPlacing();
            }
        }
        else if (Kit.Button("Place in the world", Shortcuts.WithShortcut("Pick it up again", StudioCommand.PlaceAgain), whyNotPlace))
        {
            var label = chosen ?? plural;
            bench.StartPlacing(bench.Brush is { } held && ReferenceEquals(held.Owner, owner) ? held : brushFor?.Invoke(label) ?? new Brush(owner, label, addAround, whyNoRoom));
        }

        var allOfThem = inTheScene == 1 ? $"Remove the 1 {one ?? plural.TrimEnd('s')} in this scene?" : $"Remove all {inTheScene} {plural} in this scene?";
        if (Confirm.Button($"Remove all {plural}", allOfThem, "Remove them", whyNot: whyNot ?? (inTheScene == 0 ? $"No {plural} in the scene." : null)))
        {
            bench.Apply(withoutAll);
        }
    }
}
