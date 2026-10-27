using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The selected zone: its shape, how far it reaches and fades, where it lies among the others, and the environment inside it.
internal sealed class ZoneEditor(Workbench bench, EnvironmentBoard board, EnvironmentEditor environment)
{
    private const float DegreesPerRadian = 180f / MathF.PI;

    private static readonly string[] ShapeNames = Enum.GetNames<ZoneShape>();

    private Zone? Selected => bench.Selection.Selected is { } id ? bench.Scene.ZoneWith(id) : null;

    public void DrawShape()
    {
        if (Selected is not { } zone)
        {
            return;
        }

        using (var grid = new PropertyGrid("zone"))
        {
            if (grid.Shown)
            {
                DrawSize(zone);
                DrawLayer(zone);
            }
        }

        DrawStanding(zone);
    }

    // For the card of the selection: its shape, how far it reaches and fades, and how strongly it is laid on.
    public void DrawShort(bool brief)
    {
        if (Selected is not { } zone)
        {
            return;
        }

        using var grid = new PropertyGrid("zone");
        if (grid.Shown)
        {
            DrawSize(zone, onTheCard: true, withStrength: !brief);
        }
    }

    public void DrawEnvironment()
    {
        if (Selected is not { } zone)
        {
            return;
        }

        if (zone.Look.IsEmpty)
        {
            Kit.MutedWrapped("Changes nothing yet. Choose a weather or switch on layers.");
        }
        else if (zone.Strength <= 0f)
        {
            Kit.MutedWrapped("Off: guests see nothing until a cue turns it on.");
        }

        board.Zone = zone.Id;
        environment.Draw();
    }

    private void DrawSize(Zone zone, bool onTheCard = false, bool withStrength = true)
    {
        var id = zone.Id;
        var shape = (int)zone.Shape;
        PropertyGrid.Row("Shape", "A box can be turned. A sphere can't.");
        if (ImGui.Combo("##shape", ref shape, ShapeNames, ShapeNames.Length) && shape != (int)zone.Shape)
        {
            bench.Apply(scene => scene.Rezoned(id, each => each with { Shape = (ZoneShape)shape }));
        }

        if (zone.Shape == ZoneShape.Sphere)
        {
            var radius = zone.Radius;
            PropertyGrid.Row("Radius", "Full-strength reach, in yalms.");
            if (ImGui.DragFloat("##radius", ref radius, 0.05f, ZoneLimits.SmallestExtent, ZoneLimits.LargestExtent, "%.2f"))
            {
                bench.Apply(scene => scene.Rezoned(id, each => each with { Extent = new Vector3(radius) }), gesture: $"zone size {id}");
            }
        }
        else
        {
            var size = zone.Extent * 2f;
            PropertyGrid.Row("Size", "Full-strength width, height and depth, in yalms.");
            if (ImGui.DragFloat3("##size", ref size, 0.1f, ZoneLimits.SmallestExtent * 2f, ZoneLimits.LargestExtent * 2f, "%.2f"))
            {
                bench.Apply(scene => scene.Rezoned(id, each => each with { Extent = size / 2f }), gesture: $"zone size {id}");
            }

            var degrees = zone.TurnRadians * DegreesPerRadian;
            if (!onTheCard)
            {
                PropertyGrid.Row("Turn", "About the upright axis only.");
                if (ImGui.DragFloat("##turn", ref degrees, 0.5f, -180f, 180f, "%.1f°"))
                {
                    bench.Apply(scene => scene.Rezoned(id, each => each with { TurnRadians = degrees / DegreesPerRadian }), gesture: $"zone turn {id}");
                }
            }
        }

        var falloff = zone.Falloff;
        PropertyGrid.Row("Fade over", "How far past its edge it fades out.");
        if (ImGui.DragFloat("##falloff", ref falloff, 0.05f, 0f, ZoneLimits.LongestFalloff, "%.2f"))
        {
            bench.Apply(scene => scene.Rezoned(id, each => each with { Falloff = falloff }), gesture: $"zone fade {id}");
        }

        if (!withStrength)
        {
            return;
        }

        var strength = zone.Strength;
        PropertyGrid.Row("Strength", "At 0 it's off until a cue turns it on.");
        if (ImGui.SliderFloat("##strength", ref strength, 0f, 1f, strength <= 0f ? "Off" : "%.2f"))
        {
            bench.Apply(scene => scene.Rezoned(id, each => each with { Strength = strength }), gesture: $"zone strength {id}");
        }
    }

    private void DrawLayer(Zone zone)
    {
        var zones = bench.Scene.Zones;
        if (zones.Count < 2)
        {
            return;
        }

        var id = zone.Id;
        var place = zones.IndexOf(zone);
        PropertyGrid.Row("Layer", "Higher layers lie over lower ones.");
        if (Kit.IconButton(FontAwesomeIcon.ArrowUp, "Move up a layer", place == zones.Count - 1 ? "Already on top." : null))
        {
            bench.Apply(scene => scene.WithZoneMoved(id, 1));
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.ArrowDown, "Move down a layer", place == 0 ? "Already at the bottom." : null))
        {
            bench.Apply(scene => scene.WithZoneMoved(id, -1));
        }

        ImGui.SameLine();
        Kit.Muted($"{place + 1} of {zones.Count}");
    }

    private void DrawStanding(Zone zone)
    {
        if (bench.PlayerPosition is { } position)
        {
            Kit.MutedWrapped($"Showing at {zone.WeightAt(position):P0} where you stand.");
        }

        if (bench.Kept.Hidden.Contains(zone.Id))
        {
            Kit.Notice(FontAwesomeIcon.EyeSlash, "Hidden for you; guests still see it.", Palette.Muted);
        }
    }
}
