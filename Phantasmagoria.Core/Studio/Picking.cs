using System.Numerics;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Studio;

// What a click in the world selects in World-first.
public enum PickingReach
{
    MarkersAndItems,
    MarkersOnly,
    Nothing,
}

public readonly record struct Ray(Vector3 Origin, Vector3 Direction)
{
    // The ray from the camera through a point of the game's view, given from -1 to 1 each way with up positive.
    public static Ray? Through(Matrix4x4 view, Matrix4x4 projection, Vector2 point)
    {
        if (!Matrix4x4.Invert(view, out var world) || projection.M11 == 0f || projection.M22 == 0f)
        {
            return null;
        }

        var direction = Vector3.TransformNormal(new Vector3(point.X / projection.M11, point.Y / projection.M22, -1f), world);
        var length = direction.Length();
        return float.IsFinite(length) && length > 0f ? new Ray(world.Translation, direction / length) : null;
    }

    public Vector3 At(float distance) => Origin + Direction * distance;
}

// A light, an effect or a zone: it has no shape to click, so it is picked by a marker at its place on the screen.
public readonly record struct PickMarker(Guid Id, Vector2 OnScreen, float Distance, bool IsLocked = false);

// A furnishing: its own box about its origin, and where it stands.
public readonly record struct PickBox(Guid Id, Vector3 Min, Vector3 Max, Placement Placement, bool IsLocked = false)
{
    public IEnumerable<Vector3> Corners()
    {
        for (var corner = 0; corner < 8; corner++)
        {
            var local = new Vector3((corner & 1) == 0 ? Min.X : Max.X, (corner & 2) == 0 ? Min.Y : Max.Y, (corner & 4) == 0 ? Min.Z : Max.Z);
            yield return Vector3.Transform(local * Placement.Scale, Placement.Rotation) + Placement.Position;
        }
    }
}

public readonly record struct Picked(Guid Id, float Distance, bool IsMarker);

public static class Picking
{
    // How near the pointer a marker's middle must be, in unscaled pixels.
    public const float MarkerReach = 14f;

    // What stands this far behind a wall or a floor is hidden by it.
    public const float BehindAWall = 0.25f;

    // How far along the ray it enters the box, by the slab method in the box's own space. A box the camera is inside
    // is not entered: a backdrop that holds the whole room must not take every click.
    public static float? Enters(Ray ray, PickBox box)
    {
        var scale = box.Placement.Scale;
        if (MathF.Abs(scale.X) < 1e-6f || MathF.Abs(scale.Y) < 1e-6f || MathF.Abs(scale.Z) < 1e-6f)
        {
            return null;
        }

        var turnedBack = Quaternion.Conjugate(box.Placement.Rotation);
        var origin = Vector3.Transform(ray.Origin - box.Placement.Position, turnedBack) / scale;
        var direction = Vector3.Transform(ray.Direction, turnedBack) / scale;
        var (near, far) = (float.MinValue, float.MaxValue);
        for (var axis = 0; axis < 3; axis++)
        {
            var (from, along, low, high) = (origin[axis], direction[axis], box.Min[axis], box.Max[axis]);
            if (MathF.Abs(along) < 1e-9f)
            {
                if (from < low || from > high)
                {
                    return null;
                }

                continue;
            }

            var (one, other) = ((low - from) / along, (high - from) / along);
            (near, far) = (MathF.Max(near, MathF.Min(one, other)), MathF.Min(far, MathF.Max(one, other)));
            if (near > far)
            {
                return null;
            }
        }

        return near > 0f && float.IsFinite(near) ? near : null;
    }

    // Everything a click here could mean, in the order it is taken: markers nearest first, then boxes nearest first.
    // What stands behind a wall is left out, and so is what is locked, unless the click goes through.
    public static IReadOnlyList<Picked> Under(
        Ray ray,
        Vector2 pointer,
        IEnumerable<PickMarker> markers,
        IEnumerable<PickBox> boxes,
        float markerReach,
        float? wallAt,
        bool through,
        PickingReach reach)
    {
        if (reach == PickingReach.Nothing)
        {
            return [];
        }

        bool InSight(float distance, bool locked) => through || (!locked && (wallAt is not { } wall || distance <= wall + BehindAWall));
        var onMarkers = markers
            .Where(marker => Vector2.Distance(marker.OnScreen, pointer) <= markerReach && InSight(marker.Distance, marker.IsLocked))
            .OrderBy(marker => marker.Distance)
            .Select(marker => new Picked(marker.Id, marker.Distance, IsMarker: true));
        if (reach == PickingReach.MarkersOnly)
        {
            return [.. onMarkers];
        }

        var inBoxes = boxes
            .Select(box => (box, At: Enters(ray, box)))
            .Where(hit => hit.At is { } at && InSight(at, hit.box.IsLocked))
            .OrderBy(hit => hit.At)
            .Select(hit => new Picked(hit.box.Id, hit.At!.Value, IsMarker: false));
        return [.. onMarkers, .. inBoxes];
    }
}

// Clicking again in the same place takes the next thing behind, and comes round to the first.
public sealed class PickCycle
{
    public const float SamePlace = 4f;

    private Vector2? clickedAt;
    private Guid? took;

    public Picked? Next(IReadOnlyList<Picked> candidates, Vector2 pointer, float samePlace)
    {
        if (candidates.Count == 0)
        {
            (clickedAt, took) = (null, null);
            return null;
        }

        var index = 0;
        if (clickedAt is { } before && took is { } last && Vector2.Distance(before, pointer) <= samePlace)
        {
            for (var at = 0; at < candidates.Count; at++)
            {
                if (candidates[at].Id == last)
                {
                    index = (at + 1) % candidates.Count;
                }
            }
        }

        (clickedAt, took) = (pointer, candidates[index].Id);
        return candidates[index];
    }
}

// A click in the world: a press where the world was free to take it, let go soon and in nearly the same spot.
// A press that moves is the start of a camera drag, and is no click.
public sealed class WorldClick
{
    public const float FurthestMove = 4f;
    public const long LongestMs = 400;

    private (Vector2 At, long AtMs)? pressed;
    private bool wasDown;

    // True in the frame the click ends.
    public bool Follow(bool isDown, Vector2 pointer, bool theWorldIsFree, long nowMs, float furthestMove)
    {
        var clicked = false;
        if (isDown && !wasDown)
        {
            pressed = theWorldIsFree ? (pointer, nowMs) : null;
        }
        else if (!isDown)
        {
            clicked = wasDown && pressed is { } began && Vector2.Distance(began.At, pointer) <= furthestMove && nowMs - began.AtMs <= LongestMs;
            pressed = null;
        }

        wasDown = isDown;
        return clicked;
    }

    // A button held when the picker comes back is not a press.
    public void Forget(bool isDown) => (pressed, wasDown) = (null, isDown);
}

public enum ClickTaker
{
    AWindow,
    TheHandle,
    ThePlacingTool,
    TheGame,
    ThePicker,
}

// Who a click in the world belongs to. The first to claim it keeps it: a window, the handle of the selection, the
// placing tool while anything is armed, the game when it has something of its own nearer, and only then the picker.
public static class ClickOrder
{
    public static ClickTaker Of(bool isOverAWindow, bool isOnTheHandle, bool somethingIsArmed, float? theGamesTargetAt, float? candidateAt) =>
        isOverAWindow ? ClickTaker.AWindow
        : isOnTheHandle ? ClickTaker.TheHandle
        : somethingIsArmed ? ClickTaker.ThePlacingTool
        : theGamesTargetAt is { } target && (candidateAt is not { } candidate || target < candidate) ? ClickTaker.TheGame
        : ClickTaker.ThePicker;

    public static bool TheWorldIsFree(bool isOverAWindow, bool isOnTheHandle, bool somethingIsArmed) =>
        Of(isOverAWindow, isOnTheHandle, somethingIsArmed, null, null) == ClickTaker.ThePicker;
}

// What a click would take is outlined once the pointer has rested on it a moment.
public sealed class HoverRest
{
    public const long RestsAfterMs = 80;

    private Guid? over;
    private long since;

    public bool Rested(Guid? id, long nowMs)
    {
        if (id != over)
        {
            (over, since) = (id, nowMs);
        }

        return id is not null && nowMs - since >= RestsAfterMs;
    }
}
