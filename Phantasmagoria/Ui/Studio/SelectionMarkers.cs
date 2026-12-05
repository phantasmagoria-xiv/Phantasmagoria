using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// A ring and a name in the world where the selection stands, so it can be found in a full room.
// A selected zone is also drawn: its shape, and fainter around it where its fade runs out. So is the zone that
// selected content belongs to, and the content's name says which zone that is.
internal sealed class SelectionMarkers(Workbench bench, IGameGui gameGui)
{
    private const int StepsToACorner = 10;
    private const float BandOpacity = 0.4f;

    private (Scene? Scene, int Changes) markedFor;
    private (Vector3 Position, string Label)? marker;
    private Zone? zone;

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
            zone = !selection.IsSeveral && selection.Selected is { } id ? bench.Scene.ZoneWith(id) : null;
            zone ??= bench.Facts.SharedZone is { } holding ? bench.Scene.ZoneWith(holding) : null;
        }

        var canvas = ImGui.GetBackgroundDrawList();
        if (zone is not null)
        {
            Outline(canvas, zone);
        }

        if (marker is not { } found || !gameGui.WorldToScreen(found.Position, out var onScreen))
        {
            return;
        }

        var radius = Kit.Scaled(9f);
        var colour = Palette.Packed(Palette.Accent);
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

        if (selection.Selected is not { } id || bench.Scene.PlacementOf(id) is not { } placement)
        {
            return null;
        }

        return (placement.Position, bench.ZoneOf(id) is { } holding ? $"{bench.LabelOf(id)}, in {bench.LabelOf(holding)}" : bench.LabelOf(id));
    }

    private void Outline(ImDrawListPtr canvas, Zone outlined)
    {
        var edge = Palette.Packed(Palette.Accent);
        var band = Palette.Packed(Palette.Faded(Palette.Accent, BandOpacity));
        var centre = outlined.Centre;
        var east = Vector3.Transform(Vector3.UnitX, outlined.Turn);
        var north = Vector3.Transform(Vector3.UnitZ, outlined.Turn);
        var up = Vector3.UnitY;

        if (outlined.Shape == ZoneShape.Sphere)
        {
            Rings(canvas, centre, east, up, north, Vector3.Zero, outlined.Radius, edge);
            if (outlined.Falloff > 0f)
            {
                Rings(canvas, centre, east, up, north, Vector3.Zero, outlined.Radius + outlined.Falloff, band);
            }

            return;
        }

        var reach = outlined.Extent;
        Loop(canvas, centre + up * reach.Y, east, north, reach.X, reach.Z, 0f, edge);
        Loop(canvas, centre - up * reach.Y, east, north, reach.X, reach.Z, 0f, edge);
        Loop(canvas, centre + east * reach.X, north, up, reach.Z, reach.Y, 0f, edge);
        Loop(canvas, centre - east * reach.X, north, up, reach.Z, reach.Y, 0f, edge);
        if (outlined.Falloff > 0f)
        {
            Rings(canvas, centre, east, up, north, reach, outlined.Falloff, band);
        }
    }

    // The shape cut through its middle three ways: level, and upright along each of its sides.
    private void Rings(ImDrawListPtr canvas, Vector3 centre, Vector3 east, Vector3 up, Vector3 north, Vector3 reach, float rounding, uint colour)
    {
        Loop(canvas, centre, east, north, reach.X, reach.Z, rounding, colour);
        Loop(canvas, centre, east, up, reach.X, reach.Y, rounding, colour);
        Loop(canvas, centre, north, up, reach.Z, reach.Y, rounding, colour);
    }

    // A rectangle with rounded corners, drawn in the world. With no sides it is a circle, with no rounding a plain rectangle.
    // A stretch that passes behind the camera is left out.
    private void Loop(ImDrawListPtr canvas, Vector3 centre, Vector3 along, Vector3 across, float halfAlong, float halfAcross, float rounding, uint colour)
    {
        const int Corners = 4;
        var points = Corners * (StepsToACorner + 1);
        var (before, beforeIsAhead) = (Vector2.Zero, false);
        for (var index = 0; index <= points; index++)
        {
            var (corner, step) = Math.DivRem(index % points, StepsToACorner + 1);
            var angle = (corner + step / (float)StepsToACorner) * MathF.PI / 2f;
            var alongSide = corner is 0 or 3 ? halfAlong : -halfAlong;
            var acrossSide = corner is 0 or 1 ? halfAcross : -halfAcross;
            var point = centre
                + along * (alongSide + MathF.Cos(angle) * rounding)
                + across * (acrossSide + MathF.Sin(angle) * rounding);
            var isAhead = gameGui.WorldToScreen(point, out var onScreen, out _);
            if (index > 0 && isAhead && beforeIsAhead)
            {
                canvas.AddLine(before, onScreen, colour, 1.5f);
            }

            (before, beforeIsAhead) = (onScreen, isAhead);
        }
    }
}
