using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Cameras;
using Phantasmagoria.Interop.Collision;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// Selecting by clicking in the world. Lights, effects and zones have no shape, so each wears a marker and is picked by
// it. A furnishing is picked by its box. A click belongs first to any window, then to the handle, then to the placing
// tool, then to the game when it has something of its own nearer, and only then to this. The mouse is read, not taken:
// only a click on a marker is kept from the game. A right-click released on an item selects it and opens the wheel there.
internal sealed class WorldPicker(Workbench bench, IGameGui gameGui, ITargetManager targets, GizmoOverlay gizmo, GroundProbe probe, FurnishingBounds bounds, ActionWheel wheel)
{
    private const float FurthestWall = 400f;
    private const float MarkerSize = 5f;
    private const ImGuiWindowFlags Catcher = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;

    private static readonly int[] Axes = [1, 2, 4];

    private readonly WorldClick left = new();
    private readonly WorldClick right = new();
    private readonly PickCycle cycle = new();
    private readonly HoverRest rest = new();
    private readonly List<PickMarker> markers = [];
    private readonly List<PickBox> boxes = [];
    private bool theCatcherHadThePointer;
    private bool theRightButtonWasDown;
    private Vector3 lookedWhenPressed;
    private int drawnInFrame = -2;
    private int pickedInFrame = -2;

    // A pick is a touch of the Studio, as a click on one of its pieces is.
    public bool PickedThisFrame => pickedInFrame == ImGui.GetFrameCount();

    // The corners of a furnishing's box on screen, as last measured. None for anything else.
    public IEnumerable<Vector2> OutlineOf(Guid id)
    {
        foreach (var box in boxes.Where(each => each.Id == id))
        {
            foreach (var corner in box.Corners())
            {
                if (gameGui.WorldToScreen(corner, out var onScreen, out _))
                {
                    yield return onScreen;
                }
            }
        }
    }

    // Every frame World-first shows a building workspace with a stage to edit.
    public void Draw()
    {
        var frame = ImGui.GetFrameCount();
        var (leftIsDown, rightIsDown) = (SystemKeys.IsDown(SystemKeys.LeftMouseButton), SystemKeys.IsDown(SystemKeys.RightMouseButton));
        var resumed = frame - drawnInFrame > 1;
        drawnInFrame = frame;
        var caught = theCatcherHadThePointer;
        theCatcherHadThePointer = false;
        var reach = bench.Layouts.Layout.InTheWorld.Picking;
        if (resumed || reach == PickingReach.Nothing || GameCamera.Read() is not { } camera)
        {
            left.Forget(leftIsDown);
            right.Forget(rightIsDown);
            theRightButtonWasDown = rightIsDown;
            rest.Rested(null, 0);
            return;
        }

        var screen = ImGuiHelpers.MainViewport;
        var pointer = ImGui.GetMousePos();
        var onScreen = (pointer - screen.Pos) / screen.Size;
        if (Ray.Through(camera.View, camera.Projection, new Vector2(onScreen.X * 2f - 1f, 1f - onScreen.Y * 2f)) is not { } ray)
        {
            return;
        }

        Gather(ray.Origin);
        DrawMarkers();
        var io = ImGui.GetIO();
        var isFree = ClickOrder.TheWorldIsFree(io.WantCaptureMouse && !caught, gizmo.HasThePointer, bench.Placement.IsArmed);
        var now = Environment.TickCount64;
        var clicked = left.Follow(leftIsDown, pointer, isFree, now, Kit.Scaled(WorldClick.FurthestMove));
        var looks = new Vector3(camera.View.M13, camera.View.M23, camera.View.M33);
        if (rightIsDown && !theRightButtonWasDown)
        {
            lookedWhenPressed = looks;
        }

        theRightButtonWasDown = rightIsDown;
        var rightClicked = Wheel.Opens(right.Follow(rightIsDown, pointer, isFree, now, Kit.Scaled(WorldClick.FurthestMove)), lookedWhenPressed, looks);
        var isInView = onScreen is { X: >= 0f and <= 1f, Y: >= 0f and <= 1f };
        if (!isInView || !(isFree || clicked || rightClicked))
        {
            rest.Rested(null, now);
            return;
        }

        var under = Under(ray, pointer, reach, through: io.KeyAlt);
        if (clicked)
        {
            Take(under, ray, pointer, adding: io.KeyCtrl);
        }
        else if (rightClicked)
        {
            OpenTheWheel(under, ray, pointer);
        }
        else if ((!leftIsDown || caught) && under.Count > 0 && rest.Rested(under[0].Id, now))
        {
            Outline(under[0], pointer);
        }
        else if (under.Count == 0)
        {
            rest.Rested(null, now);
        }
    }

    // What is hidden, or outside the solo, is not there to be clicked.
    private void Gather(Vector3 eye)
    {
        var (scene, selection) = (bench.Scene, bench.Selection);
        markers.Clear();
        boxes.Clear();
        void Mark(Guid id, Vector3 at)
        {
            if (!selection.Hidden.Contains(id) && gameGui.WorldToScreen(at, out var onScreen, out var inView) && inView)
            {
                markers.Add(new PickMarker(id, onScreen, Vector3.Distance(eye, at), selection.Locked.Contains(id)));
            }
        }

        foreach (var light in scene.Lights)
        {
            Mark(light.Id, light.Position);
        }

        foreach (var effect in scene.Effects)
        {
            Mark(effect.Id, effect.Position);
        }

        foreach (var zone in scene.Zones)
        {
            Mark(zone.Id, zone.Centre);
        }

        foreach (var item in scene.Furnishings)
        {
            if (!selection.Hidden.Contains(item.Id) && bounds.Of(item, eye, selection.Locked.Contains(item.Id)) is { } box)
            {
                boxes.Add(box);
            }
        }
    }

    private IReadOnlyList<Picked> Under(Ray ray, Vector2 pointer, PickingReach reach, bool through) =>
        Picking.Under(ray, pointer, markers, boxes, Kit.Scaled(Picking.MarkerReach), through ? null : probe.DistanceAlong(ray.Origin, ray.Direction, FurthestWall), through, reach);

    // A click on a guest in front of an item is meant for the guest.
    private void Take(IReadOnlyList<Picked> under, Ray ray, Vector2 pointer, bool adding)
    {
        if (TheGameTakes(ray, under.Count > 0 ? under[0].Distance : null) || cycle.Next(under, pointer, Kit.Scaled(PickCycle.SamePlace)) is not { } picked)
        {
            return;
        }

        if (adding)
        {
            bench.Selection.Toggle(picked.Id);
        }
        else
        {
            bench.Selection.Selected = picked.Id;
        }

        bench.LookAtTheSelection();
        pickedInFrame = ImGui.GetFrameCount();
    }

    // The wheel is for what is under the pointer: something not selected is selected first, alone.
    private void OpenTheWheel(IReadOnlyList<Picked> under, Ray ray, Vector2 pointer)
    {
        if (under.Count == 0 || TheGameTakes(ray, under[0].Distance))
        {
            return;
        }

        if (!bench.Selection.All.Contains(under[0].Id))
        {
            bench.Selection.Selected = under[0].Id;
        }

        bench.LookAtTheSelection();
        pickedInFrame = ImGui.GetFrameCount();
        wheel.Open(pointer);
    }

    private bool TheGameTakes(Ray ray, float? nearest)
    {
        float? theGamesTargetAt = targets.MouseOverTarget is { } target ? Vector3.Distance(ray.Origin, target.Position) : null;
        return ClickOrder.Of(false, false, false, theGamesTargetAt, nearest) != ClickTaker.ThePicker;
    }

    // A dot for each light, a diamond for each effect and a square for each zone, so they are told apart without colour.
    private void DrawMarkers()
    {
        var (scene, selection) = (bench.Scene, bench.Selection);
        var canvas = ImGui.GetBackgroundDrawList();
        var size = Kit.Scaled(MarkerSize);
        foreach (var marker in markers)
        {
            var at = marker.OnScreen;
            var ink = Palette.Packed(selection.All.Contains(marker.Id) ? Palette.Accent : marker.IsLocked ? Palette.Muted : Palette.Text);
            var edge = Palette.Packed(Palette.Faded(Palette.Base, 0.85f));
            if (scene.Lights.Any(light => light.Id == marker.Id))
            {
                canvas.AddCircleFilled(at, size + 1.5f, edge, 16);
                canvas.AddCircleFilled(at, size, ink, 16);
            }
            else if (scene.Effects.Any(effect => effect.Id == marker.Id))
            {
                var reach = size + 2f;
                canvas.AddQuadFilled(at - new Vector2(0f, reach + 1.5f), at + new Vector2(reach + 1.5f, 0f), at + new Vector2(0f, reach + 1.5f), at - new Vector2(reach + 1.5f, 0f), edge);
                canvas.AddQuadFilled(at - new Vector2(0f, reach), at + new Vector2(reach, 0f), at + new Vector2(0f, reach), at - new Vector2(reach, 0f), ink);
            }
            else
            {
                canvas.AddRectFilled(at - new Vector2(size + 1.5f), at + new Vector2(size + 1.5f), edge);
                canvas.AddRect(at - new Vector2(size), at + new Vector2(size), ink, 0f, ImDrawFlags.None, Kit.Scaled(2f));
            }
        }
    }

    // What a click would take, shown before the click: a ring round a marker, or the edges of a furnishing's box, and its name.
    private void Outline(Picked candidate, Vector2 pointer)
    {
        var canvas = ImGui.GetBackgroundDrawList();
        var ink = Palette.Packed(Palette.Text);
        if (candidate.IsMarker)
        {
            var marker = markers.Find(each => each.Id == candidate.Id);
            canvas.AddCircle(marker.OnScreen, Kit.Scaled(Picking.MarkerReach), ink, 24, Kit.Scaled(1.5f));
            KeepFromTheGame(marker.OnScreen);
        }
        else
        {
            Vector3[] corners = [.. boxes.Find(each => each.Id == candidate.Id).Corners()];
            for (var one = 0; one < corners.Length; one++)
            {
                foreach (var bit in Axes)
                {
                    var other = one | bit;
                    if (other != one && gameGui.WorldToScreen(corners[one], out var from, out _) && gameGui.WorldToScreen(corners[other], out var to, out _))
                    {
                        canvas.AddLine(from, to, ink, Kit.Scaled(1.5f));
                    }
                }
            }
        }

        var label = bench.LabelOf(candidate.Id);
        var at = pointer + new Vector2(Kit.Scaled(16f), Kit.Scaled(12f));
        canvas.AddRectFilled(at - new Vector2(Kit.Scaled(4f), Kit.Scaled(2f)), at + ImGui.CalcTextSize(label) + new Vector2(Kit.Scaled(4f), Kit.Scaled(2f)), Palette.Packed(Palette.Faded(Palette.Base, 0.85f)), Kit.Scaled(4f));
        canvas.AddText(at, ink, label);
    }

    // A small window over the marker takes the click, as the handle's does, so the game does not also change its target.
    private void KeepFromTheGame(Vector2 marker)
    {
        var side = new Vector2(Kit.Scaled(Picking.MarkerReach) * 2f);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(marker - side / 2f);
        ImGui.SetNextWindowSize(side);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##phantasmagoria-marker", Catcher))
        {
            ImGui.InvisibleButton("marker", side);
            theCatcherHadThePointer = ImGui.IsWindowHovered();
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }
}
