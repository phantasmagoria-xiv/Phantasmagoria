using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Bindings.ImGuizmo;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Cameras;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui;

internal sealed class GizmoOverlay(SceneRealiser realiser, SceneSelection selection, StudioLayoutStore layouts)
{
    private const ImGuiWindowFlags Chrome =
        ImGuiWindowFlags.NoDecoration
        | ImGuiWindowFlags.NoBackground
        | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoBringToFrontOnFocus
        | ImGuiWindowFlags.NoNav;

    private bool pointerIsOnTheGizmo;

    public void Draw()
    {
        if (!selection.GizmoShown
            || HandleOfTheSelection() is not { } placement
            || GameCamera.Read() is not { } camera)
        {
            pointerIsOnTheGizmo = false;
            return;
        }

        var screen = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(screen);
        var flags = pointerIsOnTheGizmo ? Chrome : Chrome | ImGuiWindowFlags.NoInputs;
        if (ImGui.Begin("##phantasmagoria-gizmo", flags))
        {
            ImGuizmo.BeginFrame();
            ImGuizmo.SetDrawlist();
            ImGuizmo.SetRect(0f, 0f, screen.X, screen.Y);
            ImGuizmo.AllowAxisFlip(false);

            var action = SeveralAreMovable ? ActionAllowedForSeveral() : ActionAllowedFor(TheOneMovable);
            if (Manipulate(camera, placement, action) is { } moved && moved != placement)
            {
                Apply(placement, moved);
            }

            pointerIsOnTheGizmo = ImGuizmo.IsOver() || ImGuizmo.IsUsing();
        }

        ImGui.End();
    }

    private bool SeveralAreMovable => selection.Movable.Count > 1;

    private Guid? TheOneMovable => selection.Movable.Count == 1 ? selection.Movable.First() : null;

    // Several items share one handle at their centre. It starts each frame unturned, so what comes back is that frame's turn.
    // Locked items are left out, so a selection that is all locked has no handle.
    private Placement? HandleOfTheSelection()
    {
        var scene = realiser.Editor.Current;
        if (SeveralAreMovable)
        {
            return scene.CentreOf(selection.Movable) is { } centre ? Placement.At(centre) : null;
        }

        return TheOneMovable is { } id ? scene.PlacementOf(id) : null;
    }

    private void Apply(Placement before, Placement after)
    {
        if (!SeveralAreMovable)
        {
            if (TheOneMovable is { } id)
            {
                realiser.Editor.Apply(scene => scene.Placed(id, after), gesture: $"place {id}");
            }

            return;
        }

        var ids = selection.Movable.ToHashSet();
        if (after.Rotation != before.Rotation)
        {
            realiser.Editor.Apply(scene => scene.Turned(ids, before.Position, after.Rotation), gesture: $"turn {selection.Changes}");
        }
        else
        {
            realiser.Editor.Apply(scene => scene.Moved(ids, after.Position - before.Position), gesture: $"move {selection.Changes}");
        }
    }

    private GizmoAction ActionAllowedForSeveral() => selection.Action == GizmoAction.Turn ? GizmoAction.Turn : GizmoAction.Move;

    private GizmoAction ActionAllowedFor(Guid? id)
    {
        var scene = realiser.Editor.Current;
        var isFurnishing = scene.Furnishings.Any(item => item.Id == id);
        var isLight = scene.Lights.Any(item => item.Id == id);

        return selection.Action switch
        {
            GizmoAction.Turn when isFurnishing || isLight => GizmoAction.Turn,
            GizmoAction.Scale when isFurnishing => GizmoAction.Scale,
            _ => GizmoAction.Move,
        };
    }

    private Placement? Manipulate(CameraMatrices camera, Placement placement, GizmoAction action)
    {
        var operation = action switch
        {
            GizmoAction.Turn => ImGuizmoOperation.Rotate,
            GizmoAction.Scale => ImGuizmoOperation.Scale,
            _ => ImGuizmoOperation.Translate,
        };
        var mode = selection.AlongWorldAxes && action != GizmoAction.Scale ? ImGuizmoMode.World : ImGuizmoMode.Local;

        var (view, projection) = camera;
        var matrix =
            Matrix4x4.CreateScale(placement.Scale)
            * Matrix4x4.CreateFromQuaternion(placement.Rotation)
            * Matrix4x4.CreateTranslation(placement.Position);

        var changed = layouts.Layout.Snapping is { IsOn: true } snapping
            ? ManipulateInSteps(ref view, ref projection, operation, mode, ref matrix, StepOf(snapping, action))
            : ImGuizmo.Manipulate(ref view.M11, ref projection.M11, operation, mode, ref matrix.M11);
        if (!changed || !Matrix4x4.Decompose(matrix, out var scale, out var rotation, out var position))
        {
            return null;
        }

        return action switch
        {
            GizmoAction.Turn => placement with { Rotation = Quaternion.Normalize(rotation) },
            GizmoAction.Scale => placement with { Scale = scale },
            _ => placement with { Position = position },
        };
    }

    private static float StepOf(Snapping snapping, GizmoAction action) => action switch
    {
        GizmoAction.Turn => snapping.TurnDegrees,
        GizmoAction.Scale => snapping.ScaleStep,
        _ => snapping.MoveStep,
    };

    private static bool ManipulateInSteps(ref Matrix4x4 view, ref Matrix4x4 projection, ImGuizmoOperation operation, ImGuizmoMode mode, ref Matrix4x4 matrix, float step)
    {
        var steps = new Vector3(step);
        var change = Matrix4x4.Identity;
        return ImGuizmo.Manipulate(ref view.M11, ref projection.M11, operation, mode, ref matrix.M11, ref change.M11, ref steps.X);
    }
}
