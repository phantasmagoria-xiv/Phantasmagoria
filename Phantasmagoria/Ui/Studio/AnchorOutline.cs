using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Studio;

// Projection Anchors drawn on the ground while the Studio is open in the open world: the outline of the anchor underfoot
// and, fainter, the line inside it where its look has fully faded in, unless the player turned outlines off. And the
// outline of an anchor being set down or resized, with every other anchor known nearby, fainter, to keep clear of.
internal sealed class AnchorOutline(Workbench bench, ProjectionAnchors anchors, AnchorEditor editor, ConsentGate consent, IGameGui gameGui)
{
    private const int StepsToASide = 12;
    private const float FadeOpacity = 0.45f;
    private const float OthersOpacity = 0.3f;

    public void Draw()
    {
        if (!editor.Applies)
        {
            return;
        }

        var canvas = ImGui.GetBackgroundDrawList();
        var site = bench.Site;
        var placing = editor.Draft is not null || editor.Reshaped is not null;
        if (placing)
        {
            foreach (var other in anchors.Tracker.Nearby.Where(nearby => nearby.Id != site?.Id))
            {
                Loop(canvas, other.Footprint.OutlinePoints(other.Position), Palette.Packed(Palette.Faded(Palette.Muted, OthersOpacity)));
            }
        }

        if (site is not null && bench.PlayerPosition is { } feet && (placing || (consent.Book.ShowsAnchorOutlines && site.IsEnteredAt(feet))))
        {
            Loop(canvas, site.Footprint.OutlinePoints(site.Position), Palette.Packed(Palette.Accent));
            if (Inset(site.Footprint, site.Position) is { } inner)
            {
                Loop(canvas, inner, Palette.Packed(Palette.Faded(Palette.Accent, FadeOpacity)));
            }
        }

        if (editor.Reshaped is { } reshaped)
        {
            Loop(canvas, reshaped.Footprint.OutlinePoints(reshaped.Position), Palette.Packed(Palette.Caution));
        }

        if (editor.Draft is { } draft)
        {
            Loop(canvas, draft.Footprint.OutlinePoints(draft.At), Palette.Packed(Palette.Accent));
            if (Inset(draft.Footprint, draft.At) is { } inner)
            {
                Loop(canvas, inner, Palette.Packed(Palette.Faded(Palette.Accent, FadeOpacity)));
            }
        }
    }

    // The line the fade has run its course by, the outline drawn in by the footprint's fade.
    private static IReadOnlyList<Vector3>? Inset(AnchorFootprint footprint, Vector3 anchor)
    {
        var outline = footprint.OutlinePoints(anchor);
        var fade = footprint.Fade;
        if (footprint.Shape == AnchorShape.Circle)
        {
            var scale = (footprint.Half.X - fade) / footprint.Half.X;
            return scale <= 0f ? null : [.. outline.Select(point => anchor + (point - anchor) * scale)];
        }

        var half = footprint.Half;
        if (half.X <= fade || half.Y <= fade)
        {
            return null;
        }

        var (sin, cos) = MathF.SinCos(footprint.Turn);
        Vector3 At(float x, float z) => new(anchor.X + cos * x + sin * z, anchor.Y, anchor.Z - sin * x + cos * z);
        var (inX, inZ) = (half.X - fade, half.Y - fade);
        return [At(-inX, -inZ), At(inX, -inZ), At(inX, inZ), At(-inX, inZ)];
    }

    // A closed outline on the ground. Each side is cut into steps, so a stretch behind the camera is left out and not the
    // whole side.
    private void Loop(ImDrawListPtr canvas, IReadOnlyList<Vector3> points, uint colour)
    {
        var steps = points.Count > 4 ? 1 : StepsToASide;
        var (before, beforeIsAhead) = (Vector2.Zero, false);
        for (var index = 0; index <= points.Count * steps; index++)
        {
            var (side, step) = Math.DivRem(index, steps);
            var from = points[side % points.Count];
            var to = points[(side + 1) % points.Count];
            var point = Vector3.Lerp(from, to, step / (float)steps);
            var isAhead = gameGui.WorldToScreen(point, out var onScreen, out _);
            if (index > 0 && isAhead && beforeIsAhead)
            {
                canvas.AddLine(before, onScreen, colour, 2f);
            }

            (before, beforeIsAhead) = (onScreen, isAhead);
        }
    }
}
