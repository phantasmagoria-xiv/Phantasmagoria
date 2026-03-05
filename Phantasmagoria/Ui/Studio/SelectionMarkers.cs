using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// A ring and a name in the world where the selection stands, so it can be found in a full room.
internal sealed class SelectionMarkers(Workbench bench, IGameGui gameGui)
{
    private (Scene? Scene, int Changes) markedFor;
    private (Vector3 Position, string Label)? marker;

    public void Draw()
    {
        if (bench.Stage is null)
        {
            return;
        }

        var selection = bench.Selection;
        if (!ReferenceEquals(markedFor.Scene, bench.Scene) || markedFor.Changes != selection.Changes)
        {
            markedFor = (bench.Scene, selection.Changes);
            marker = Find();
        }

        if (marker is not { } found || !gameGui.WorldToScreen(found.Position, out var onScreen))
        {
            return;
        }

        var radius = Kit.Scaled(9f);
        var colour = Palette.Packed(Palette.Accent);
        var canvas = ImGui.GetBackgroundDrawList();
        canvas.AddCircle(onScreen, radius, colour, 24, 2f);
        canvas.AddText(onScreen + new Vector2(radius + Kit.Scaled(4f), -radius), colour, found.Label);
    }

    private (Vector3, string)? Find()
    {
        var selection = bench.Selection;
        if (selection.IsSeveral)
        {
            return bench.Scene.CentreOf(selection.All) is { } centre ? (centre, $"{selection.All.Count} items") : null;
        }

        return selection.Selected is { } id && bench.Scene.PlacementOf(id) is { } placement ? (placement.Position, bench.LabelOf(id)) : null;
    }
}
