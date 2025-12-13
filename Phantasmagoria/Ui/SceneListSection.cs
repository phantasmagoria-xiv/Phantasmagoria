using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Ui;

internal sealed class SceneListSection(
    SceneRealiser realiser,
    SceneSelection selection,
    FurnishingCatalogue furnishingNames,
    IObjectTable objects,
    IGameGui gameGui) : IProofSection
{
    private const float ListHeight = 160f;
    private const float MarkerRadius = 9f;
    private static readonly Vector3 CopyOffset = new(0.6f, 0f, 0f);
    private static readonly uint MarkerColour = ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.2f, 1f));

    private sealed record Row(Guid Id, string Label, bool CanTurn, bool CanScale);

    private bool scaleEvenly = true;

    public string Title => "Scene";

    private SceneEditor Editor => realiser.Editor;

    public void Draw()
    {
        if (realiser.Stage is null)
        {
            ImGui.Text("No stage here.");
            return;
        }

        var rows = RowsOf(Editor.Current);
        if (selection.Selected is { } gone && !Editor.Current.Contains(gone))
        {
            selection.Selected = null;
        }

        DrawList(rows);
        if (selection.Selected is { } id && rows.FirstOrDefault(row => row.Id == id) is { } row)
        {
            DrawSelected(row);
            MarkInTheWorld(row);
        }
    }

    private IReadOnlyList<Row> RowsOf(Scene scene) =>
    [
        .. scene.Furnishings.Select(item => new Row(item.Id, furnishingNames.NameOf(item.Model), CanTurn: true, CanScale: true)),
        .. scene.Lights.Select((item, index) => new Row(item.Id, $"Light {index + 1} ({item.Shape}, {item.Animation.Kind})", CanTurn: true, CanScale: false)),
        .. scene.Effects.Select(item => new Row(item.Id, $"Effect {Path.GetFileNameWithoutExtension(item.Path)}", CanTurn: false, CanScale: false)),
    ];

    private void DrawList(IReadOnlyList<Row> rows)
    {
        if (!ImGui.BeginChild("scene-items", new Vector2(0f, ListHeight), true))
        {
            ImGui.EndChild();
            return;
        }

        if (rows.Count == 0)
        {
            ImGui.Text("Nothing placed yet. Add items from the sections below.");
        }

        foreach (var row in rows)
        {
            if (ImGui.Selectable($"{row.Label}##{row.Id}", row.Id == selection.Selected))
            {
                selection.Selected = row.Id;
            }
        }

        ImGui.EndChild();
    }

    private void DrawSelected(Row row)
    {
        if (Editor.Current.PlacementOf(row.Id) is not { } placement)
        {
            return;
        }

        ImGui.Text($"Selected: {row.Label}");
        DrawGizmoChoice(row);
        var edited = placement with { Position = DrawPosition(placement.Position) };
        if (row.CanTurn)
        {
            edited = edited with { Rotation = DrawRotation(placement.Rotation) };
        }

        if (row.CanScale)
        {
            edited = edited with { Scale = DrawScale(placement.Scale) };
        }

        if (edited != placement)
        {
            Editor.Apply(scene => scene.Placed(row.Id, edited), gesture: $"place {row.Id}");
        }

        DrawActions(row, placement);
    }

    private void DrawGizmoChoice(Row row)
    {
        var shown = selection.GizmoShown;
        if (ImGui.Checkbox("Gizmo", ref shown))
        {
            selection.GizmoShown = shown;
        }

        if (!row.CanTurn)
        {
            return;
        }

        foreach (var action in Enum.GetValues<GizmoAction>().Where(action => row.CanScale || action != GizmoAction.Scale))
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(action.ToString(), selection.Action == action))
            {
                selection.Action = action;
            }
        }

        ImGui.SameLine();
        var world = selection.AlongWorldAxes;
        if (ImGui.Checkbox("World axes", ref world))
        {
            selection.AlongWorldAxes = world;
        }
    }

    private static Vector3 DrawPosition(Vector3 position)
    {
        ImGui.DragFloat3("Position", ref position, 0.02f);
        return position;
    }

    private static Quaternion DrawRotation(Quaternion rotation)
    {
        var orientation = Orientation.From(rotation);
        var degrees = new Vector3(orientation.Yaw, orientation.Pitch, orientation.Roll);
        return ImGui.DragFloat3("Turn, tilt, roll (degrees)", ref degrees, 0.5f, -180f, 180f)
            ? new Orientation(degrees.X, degrees.Y, degrees.Z).ToQuaternion()
            : rotation;
    }

    private Vector3 DrawScale(Vector3 scale)
    {
        ImGui.Checkbox("Scale evenly", ref scaleEvenly);
        if (scaleEvenly)
        {
            var size = scale.X;
            ImGui.DragFloat("Scale", ref size, 0.01f, 0.05f, 20f);
            return new Vector3(size);
        }

        ImGui.DragFloat3("Scale", ref scale, 0.01f, 0.05f, 20f);
        return scale;
    }

    private void DrawActions(Row row, Placement placement)
    {
        if (ImGui.Button("Move to my feet") && objects.LocalPlayer is { } player)
        {
            var atFeet = placement with { Position = player.Position };
            Editor.Apply(scene => scene.Placed(row.Id, atFeet));
        }

        ImGui.SameLine();
        if (ImGui.Button("Duplicate"))
        {
            var copyId = Guid.NewGuid();
            if (Editor.Apply(scene => scene.WithCopyOf(row.Id, copyId, CopyOffset)))
            {
                selection.Selected = copyId;
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Delete"))
        {
            Editor.Apply(scene => scene.Without(row.Id));
        }
    }

    private void MarkInTheWorld(Row row)
    {
        if (Editor.Current.PlacementOf(row.Id) is not { } placement
            || !gameGui.WorldToScreen(placement.Position, out var onScreen))
        {
            return;
        }

        var canvas = ImGui.GetBackgroundDrawList();
        canvas.AddCircle(onScreen, MarkerRadius, MarkerColour, 24, 2f);
        canvas.AddText(onScreen + new Vector2(MarkerRadius + 4f, -MarkerRadius), MarkerColour, row.Label);
    }
}
