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
    private const float ArraySpotRadius = 5f;
    private const int LargestFurnishingArray = 200;
    private const int GroupNameBytes = GroupName.Longest * 4;
    private const string OverTheLimit = "Not added: that would be more than a stage holds.";
    private static readonly Vector3 CopyOffset = new(0.6f, 0f, 0f);
    private static readonly uint MarkerColour = ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.2f, 1f));
    private static readonly string[] ArrayShapeNames = Enum.GetNames<ArrayShape>();

    private enum ArrayShape
    {
        Line,
        Circle,
        Grid,
    }

    private sealed record Row(Guid Id, string Label, bool CanTurn, bool CanScale, int MostInAnArray, string? Group);

    private bool scaleEvenly = true;
    private string groupName = string.Empty;
    private string? refusal;
    private int arrayShape;
    private int arrayCount = 6;
    private float arraySpacing = 1f;
    private float arrayRadius = 2f;
    private float arrayHeading;
    private bool arrayTurnsWithTheRing = true;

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
        var present = rows.Select(row => row.Id).ToHashSet();
        selection.Forget(id => !present.Contains(id));

        DrawList(rows);
        var chosen = rows.Where(row => selection.All.Contains(row.Id)).ToArray();
        if (chosen is [var single])
        {
            DrawSelected(single);
        }
        else if (chosen.Length > 1)
        {
            DrawSeveral(chosen);
        }

        if (chosen.Length > 0)
        {
            DrawGrouping(chosen);
        }

        if (refusal is not null)
        {
            ImGui.Text(refusal);
        }
    }

    private IReadOnlyList<Row> RowsOf(Scene scene) =>
    [
        .. scene.Furnishings.Select(item => new Row(item.Id, furnishingNames.NameOf(item.Model), CanTurn: true, CanScale: true, LargestFurnishingArray, item.Group)),
        .. scene.Lights.Select((item, index) => new Row(item.Id, $"Light {index + 1} ({item.Shape}, {item.Animation.Kind})", CanTurn: true, CanScale: false, SceneBudget.Lights, item.Group)),
        .. scene.Effects.Select(item => new Row(item.Id, $"Effect {Path.GetFileNameWithoutExtension(item.Path)}", CanTurn: false, CanScale: false, SceneBudget.Effects, item.Group)),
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

        var groups = rows.Where(row => row.Group is not null)
            .GroupBy(row => row.Group!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            DrawGroup(group.Key, [.. group]);
        }

        foreach (var row in rows.Where(row => row.Group is null))
        {
            DrawRow(row);
        }

        ImGui.EndChild();
        ImGui.Text("Ctrl-click to select several; click a group's name to select all of it.");
    }

    private void DrawGroup(string name, IReadOnlyList<Row> members)
    {
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (members.All(row => selection.All.Contains(row.Id)))
        {
            flags |= ImGuiTreeNodeFlags.Selected;
        }

        var hidden = members.Count(row => selection.Hidden.Contains(row.Id));
        var state = hidden == 0 ? string.Empty : hidden == members.Count ? ", hidden" : $", {hidden} hidden";
        var open = ImGui.TreeNodeEx($"{name} ({members.Count}{state})###group {name}", flags);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
        {
            selection.Select(members.Select(row => row.Id));
        }

        if (!open)
        {
            return;
        }

        foreach (var row in members)
        {
            DrawRow(row);
        }

        ImGui.TreePop();
    }

    private void DrawRow(Row row)
    {
        var label = selection.Hidden.Contains(row.Id) ? $"{row.Label} (hidden)" : row.Label;
        if (!ImGui.Selectable($"{label}##{row.Id}", selection.All.Contains(row.Id)))
        {
            return;
        }

        if (ImGui.GetIO().KeyCtrl)
        {
            selection.Toggle(row.Id);
        }
        else
        {
            selection.Selected = row.Id;
        }
    }

    private void DrawSelected(Row row)
    {
        if (Editor.Current.PlacementOf(row.Id) is not { } placement)
        {
            return;
        }

        ImGui.Text($"Selected: {row.Label}");
        DrawGizmoChoice(row.CanTurn, row.CanScale);
        var edited = placement with { Position = DrawPosition("Position", placement.Position) };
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

        DrawActions([row.Id], placement.Position);
        DrawArray(row, placement);
        MarkInTheWorld(placement.Position, row.Label);
    }

    private void DrawSeveral(IReadOnlyList<Row> chosen)
    {
        var ids = chosen.Select(row => row.Id).ToHashSet();
        if (Editor.Current.CentreOf(ids) is not { } centre || Editor.Current.FootingOf(ids) is not { } footing)
        {
            return;
        }

        ImGui.Text($"Selected: {chosen.Count} items");
        DrawGizmoChoice(canTurn: true, canScale: false);
        var moved = DrawPosition("Centre", centre);
        if (moved != centre)
        {
            Editor.Apply(scene => scene.Moved(ids, moved - centre), gesture: $"move {selection.Changes}");
        }

        var degrees = 0f;
        if (ImGui.DragFloat("Turn together (degrees)", ref degrees, 0.5f, -180f, 180f) && degrees != 0f)
        {
            var turn = new Orientation(degrees, 0f, 0f).ToQuaternion();
            Editor.Apply(scene => scene.Turned(ids, centre, turn), gesture: $"turn {selection.Changes}");
        }

        DrawActions(ids, footing);
        MarkInTheWorld(centre, $"{chosen.Count} items");
    }

    private void DrawGizmoChoice(bool canTurn, bool canScale)
    {
        var shown = selection.GizmoShown;
        if (ImGui.Checkbox("Gizmo", ref shown))
        {
            selection.GizmoShown = shown;
        }

        if (!canTurn)
        {
            return;
        }

        foreach (var action in Enum.GetValues<GizmoAction>().Where(action => canScale || action != GizmoAction.Scale))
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

    private static Vector3 DrawPosition(string label, Vector3 position)
    {
        ImGui.DragFloat3(label, ref position, 0.02f);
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

    private void DrawActions(HashSet<Guid> ids, Vector3 standingAt)
    {
        if (ImGui.Button("Move to my feet") && objects.LocalPlayer is { } player)
        {
            var offset = player.Position - standingAt;
            Editor.Apply(scene => scene.Moved(ids, offset));
        }

        ImGui.SameLine();
        if (ImGui.Button("Duplicate"))
        {
            Duplicate(ids);
        }

        ImGui.SameLine();
        var allHidden = ids.All(selection.Hidden.Contains);
        if (ImGui.Button(allHidden ? "Show" : "Hide"))
        {
            if (allHidden)
            {
                selection.Hidden.ExceptWith(ids);
            }
            else
            {
                selection.Hidden.UnionWith(ids);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Delete"))
        {
            Editor.Apply(scene => scene.Without(ids));
        }
    }

    // One item's copy stays in its group. Copies of several arrive as groups of their own.
    private void Duplicate(HashSet<Guid> ids)
    {
        Scene copies;
        bool added;
        if (ids.Count == 1)
        {
            var copyId = Guid.NewGuid();
            added = Editor.Apply(scene => scene.WithCopyOf(ids.Single(), copyId, CopyOffset));
            copies = Editor.Current.Only(new HashSet<Guid> { copyId });
        }
        else
        {
            copies = Editor.Current.Only(ids).Moved(ids, CopyOffset).WithFreshIds(Guid.NewGuid);
            added = Editor.Apply(scene => scene.Joined(copies));
        }

        refusal = added ? null : OverTheLimit;
        if (added)
        {
            selection.Select(copies.Ids());
        }
    }

    private void DrawGrouping(IReadOnlyList<Row> chosen)
    {
        var ids = chosen.Select(row => row.Id).ToHashSet();
        var groups = chosen.Select(row => row.Group).Distinct().ToArray();
        var shared = groups is [{ } only] ? only : null;
        ImGui.Text(shared is not null ? $"In group: {shared}" : groups.Any(group => group is not null) ? "In more than one group" : "Not in a group");

        ImGui.InputTextWithHint("Group name", "a short name", ref groupName, GroupNameBytes);
        var name = GroupName.Clean(groupName);
        using (new DisabledUnless(name is not null && name != shared))
        {
            if (ImGui.Button("Group") && name is not null)
            {
                Editor.Apply(scene => scene.Grouped(ids, name));
            }
        }

        ImGui.SameLine();
        using (new DisabledUnless(groups.Any(group => group is not null)))
        {
            if (ImGui.Button("Ungroup"))
            {
                Editor.Apply(scene => scene.Grouped(ids, null));
            }
        }

        ImGui.SameLine();
        var members = shared is null ? ids : Editor.Current.MembersOf(shared);
        using (new DisabledUnless(members.Count > ids.Count))
        {
            if (ImGui.Button("Select whole group"))
            {
                selection.Select(members);
            }
        }
    }

    private void DrawArray(Row row, Placement placement)
    {
        if (!ImGui.TreeNodeEx("Array: repeat this item", ImGuiTreeNodeFlags.None))
        {
            return;
        }

        arrayCount = Math.Clamp(arrayCount, 2, row.MostInAnArray);
        ImGui.Combo("Shape##array", ref arrayShape, ArrayShapeNames, ArrayShapeNames.Length);
        ImGui.SliderInt("Count, with this one##array", ref arrayCount, 2, row.MostInAnArray);
        if ((ArrayShape)arrayShape == ArrayShape.Circle)
        {
            ImGui.SliderFloat("Radius##array", ref arrayRadius, 0.3f, 20f);
            ImGui.Checkbox("Turn each copy with the ring##array", ref arrayTurnsWithTheRing);
        }
        else
        {
            ImGui.SliderFloat("Spacing##array", ref arraySpacing, 0.2f, 6f);
        }

        ImGui.SliderFloat("Heading (degrees)##array", ref arrayHeading, -180f, 180f);

        var spots = ArraySpots(placement).ToArray();
        MarkArraySpots(spots);
        if (ImGui.Button("Make array"))
        {
            var copies = spots.Select(spot => (Id: Guid.NewGuid(), Spot: spot)).ToArray();
            var added = Editor.Apply(scene => scene.WithCopiesAt(row.Id, copies));
            refusal = added ? null : OverTheLimit;
            if (added)
            {
                selection.Select([.. copies.Select(copy => copy.Id), row.Id]);
            }
        }

        ImGui.TreePop();
    }

    private IEnumerable<Placement> ArraySpots(Placement first) => (ArrayShape)arrayShape switch
    {
        ArrayShape.Circle => ArrayFormation.Circle(first, arrayCount, arrayRadius, arrayHeading, arrayTurnsWithTheRing),
        ArrayShape.Grid => ArrayFormation.Grid(first, arrayCount, arraySpacing, arrayHeading),
        _ => ArrayFormation.Line(first, arrayCount, arraySpacing, arrayHeading),
    };

    private void MarkArraySpots(IEnumerable<Placement> spots)
    {
        var canvas = ImGui.GetBackgroundDrawList();
        foreach (var spot in spots)
        {
            if (gameGui.WorldToScreen(spot.Position, out var onScreen))
            {
                canvas.AddCircle(onScreen, ArraySpotRadius, MarkerColour, 12, 1.5f);
            }
        }
    }

    private void MarkInTheWorld(Vector3 position, string label)
    {
        if (!gameGui.WorldToScreen(position, out var onScreen))
        {
            return;
        }

        var canvas = ImGui.GetBackgroundDrawList();
        canvas.AddCircle(onScreen, MarkerRadius, MarkerColour, 24, 2f);
        canvas.AddText(onScreen + new Vector2(MarkerRadius + 4f, -MarkerRadius), MarkerColour, label);
    }
}
