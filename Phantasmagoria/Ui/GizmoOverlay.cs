using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Bindings.ImGuizmo;
using Dalamud.Interface.Utility;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Cameras;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui;

internal sealed class GizmoOverlay(Workbench bench, SceneSelection selection, StudioLayoutStore layouts)
{
    private const ImGuiWindowFlags Chrome =
        ImGuiWindowFlags.NoDecoration
        | ImGuiWindowFlags.NoBackground
        | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoBringToFrontOnFocus
        | ImGuiWindowFlags.NoNav;

    private readonly HashSet<Guid> handled = [];
    private bool pointerIsOnTheGizmo;
    private int drawnInFrame = -1;
    private readonly List<Vector2> reach = [];

    // Whether the pointer is on the handle, or dragging it, in a frame the handle was drawn.
    public bool HasThePointer => pointerIsOnTheGizmo && ImGui.GetFrameCount() - drawnInFrame <= 1;

    // Where the handle's arms and letters reach on screen this frame, for the card to stay clear of.
    public IReadOnlyList<Vector2> Reach => reach;

    public void Draw()
    {
        drawnInFrame = ImGui.GetFrameCount();
        reach.Clear();
        HandleOnlyWhatIsInSight();
        if (!selection.GizmoShown
            || HandleOfTheSelection() is not { } placement
            || GameCamera.Read() is not { } camera)
        {
            pointerIsOnTheGizmo = false;
            return;
        }

        // The game's own view, which is not at the desktop's corner when Dalamud's windows may leave the game.
        var screen = ImGuiHelpers.MainViewport;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(screen.Pos);
        ImGui.SetNextWindowSize(screen.Size);
        var flags = pointerIsOnTheGizmo ? Chrome : Chrome | ImGuiWindowFlags.NoInputs;
        if (ImGui.Begin("##phantasmagoria-gizmo", flags))
        {
            ImGuizmo.BeginFrame();
            ImGuizmo.SetDrawlist();
            ImGuizmo.SetRect(screen.Pos.X, screen.Pos.Y, screen.Size.X, screen.Size.Y);
            ImGuizmo.AllowAxisFlip(false);
            using var themed = GizmoTheme.Wear();

            var action = SeveralAreMovable ? ActionAllowedForSeveral() : ActionAllowedFor(TheOneMovable);
            if (Manipulate(camera, placement, action) is { } moved && moved != placement)
            {
                Apply(placement, moved);
            }

            DrawLetters(camera, placement, action, screen.Pos, screen.Size);
            pointerIsOnTheGizmo = ImGuizmo.IsOver() || ImGuizmo.IsUsing();
        }

        ImGui.End();
    }

    // The axes are told apart by their letters as well as their colours.
    private void DrawLetters(CameraMatrices camera, Placement placement, GizmoAction action, Vector2 corner, Vector2 size)
    {
        var axes = AlongTheWorld(action) ? Quaternion.Identity : placement.Rotation;
        var aspect = size.X / MathF.Max(size.Y, 1f);
        var places = action == GizmoAction.Turn
            ? HandleLetters.OnTheRings(camera.View, camera.Projection, placement.Position, axes, aspect)
            : HandleLetters.AtTheTips(camera.View, camera.Projection, placement.Position, axes, aspect);
        if (action == GizmoAction.Turn)
        {
            reach.AddRange(HandleLetters.AroundTheRings(camera.View, camera.Projection, placement.Position, axes, aspect)
                .Select(seen => corner + new Vector2((seen.X + 1f) / 2f * size.X, (1f - seen.Y) / 2f * size.Y)));
        }

        var canvas = ImGui.GetWindowDrawList();
        var plate = Palette.Packed(Palette.Faded(Palette.Base, 0.85f));
        for (var axis = 0; axis < places.Length; axis++)
        {
            if (places[axis] is not { } seen)
            {
                continue;
            }

            var at = corner + new Vector2((seen.X + 1f) / 2f * size.X, (1f - seen.Y) / 2f * size.Y);
            var letter = HandleLetters.Names[axis];
            var room = ImGui.CalcTextSize(letter);
            canvas.AddCircleFilled(at, room.Y * 0.62f, plate, 16);
            reach.Add(at - new Vector2(room.Y));
            reach.Add(at + new Vector2(room.Y));
            canvas.AddText(at - room / 2f, Palette.Packed(GizmoTheme.Axes[axis]), letter);
        }
    }

    private bool AlongTheWorld(GizmoAction action) => selection.AlongWorldAxes && action != GizmoAction.Scale;

    private bool SeveralAreMovable => handled.Count > 1;

    private Guid? TheOneMovable => handled.Count == 1 ? handled.First() : null;

    // What is hidden or outside the solo is not moved by a handle that seems to hold something else.
    private void HandleOnlyWhatIsInSight()
    {
        handled.Clear();
        handled.UnionWith(selection.Movable);
        handled.ExceptWith(selection.Hidden);
    }

    // Several items share one handle at their centre. It starts each frame unturned, so what comes back is that frame's turn.
    // Locked and hidden items are left out, so a selection that is all locked or hidden has no handle.
    private Placement? HandleOfTheSelection()
    {
        var scene = bench.Scene;
        if (SeveralAreMovable)
        {
            return scene.CentreOf(handled) is { } centre ? Placement.At(centre) : null;
        }

        return TheOneMovable is { } id ? scene.PlacementOf(id) : null;
    }

    private void Apply(Placement before, Placement after)
    {
        if (!SeveralAreMovable)
        {
            if (TheOneMovable is { } id)
            {
                bench.Apply(scene => scene.Placed(id, after), gesture: $"place {id}");
            }

            return;
        }

        var ids = handled.ToHashSet();
        if (after.Rotation != before.Rotation)
        {
            bench.Apply(scene => scene.Turned(ids, before.Position, after.Rotation), gesture: $"turn {selection.Changes}");
        }
        else
        {
            bench.Apply(scene => scene.Moved(ids, after.Position - before.Position), gesture: $"move {selection.Changes}");
        }
    }

    private GizmoAction ActionAllowedForSeveral() => selection.Action == GizmoAction.Turn ? GizmoAction.Turn : GizmoAction.Move;

    private GizmoAction ActionAllowedFor(Guid? id)
    {
        var scene = bench.Scene;
        var isFurnishing = scene.Furnishings.Any(item => item.Id == id);
        var isLight = scene.Lights.Any(item => item.Id == id);
        var isEffect = scene.Effects.Any(item => item.Id == id);
        var zone = id is { } one ? scene.ZoneWith(one) : null;

        return selection.Action switch
        {
            GizmoAction.Turn when isFurnishing || isLight || isEffect || zone is { Shape: ZoneShape.Box } => GizmoAction.Turn,
            GizmoAction.Scale when isFurnishing || isEffect || zone is not null => GizmoAction.Scale,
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
        var mode = AlongTheWorld(action) ? ImGuizmoMode.World : ImGuizmoMode.Local;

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
