using System.Numerics;

namespace Phantasmagoria.Core.Studio;

// A rectangle of the screen: a piece of World-first, or a part of the game's HUD.
public readonly record struct ScreenBox(Vector2 Min, Vector2 Max)
{
    public static ScreenBox At(Vector2 corner, Vector2 size) => new(corner, corner + size);

    // The smallest box holding every point. None, when there are none.
    public static ScreenBox? Around(IEnumerable<Vector2> points)
    {
        var (min, max, any) = (new Vector2(float.MaxValue), new Vector2(float.MinValue), false);
        foreach (var point in points)
        {
            (min, max, any) = (Vector2.Min(min, point), Vector2.Max(max, point), true);
        }

        return any ? new ScreenBox(min, max) : null;
    }

    public ScreenBox Grown(float by) => new(Min - new Vector2(by), Max + new Vector2(by));

    public Vector2 Size => Max - Min;

    public Vector2 Centre => (Min + Max) / 2f;

    public float Area => MathF.Max(Size.X, 0f) * MathF.Max(Size.Y, 0f);

    public ScreenBox Moved(Vector2 by) => new(Min + by, Max + by);

    public float Shared(ScreenBox other)
    {
        var width = MathF.Min(Max.X, other.Max.X) - MathF.Max(Min.X, other.Min.X);
        var height = MathF.Min(Max.Y, other.Max.Y) - MathF.Max(Min.Y, other.Min.Y);
        return width > 0f && height > 0f ? width * height : 0f;
    }

    public bool Meets(ScreenBox other) => Shared(other) > 0f;

    public bool IsWithin(ScreenBox other) => Min.X >= other.Min.X && Min.Y >= other.Min.Y && Max.X <= other.Max.X && Max.Y <= other.Max.Y;
}

// The eight homes a piece of World-first can have: the corners of the game's view and the middles of its edges.
public enum EdgeSlot
{
    TopLeft,
    Top,
    TopRight,
    Left,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
}

// Where a host dragged a piece: the slot it was left nearest, and how far from it in unscaled pixels. Nothing is kept
// in pixels of the screen, so the place holds when the resolution, the scale or the monitor changes.
public readonly record struct KeptSlot(EdgeSlot Slot, float X, float Y)
{
    public bool IsSound => Enum.IsDefined(Slot) && float.IsFinite(X) && float.IsFinite(Y);
}

public static class EdgeSlots
{
    // A place is in the game's way when the HUD takes a sixth of the piece, or the piece takes a quarter of one part of the HUD.
    public const float TooMuchOfThePiece = 1f / 6f;
    public const float TooMuchOfTheHud = 0.25f;

    // A piece steps in from its edge no further than this share of the screen: the middle belongs to the game.
    public const float FurthestInward = 0.25f;

    // Which point of the screen a slot is, and which point of a piece is put there: (0.5, 1) is the middle of the bottom edge.
    public static Vector2 PivotOf(EdgeSlot slot) => slot switch
    {
        EdgeSlot.TopLeft => new(0f, 0f),
        EdgeSlot.Top => new(0.5f, 0f),
        EdgeSlot.TopRight => new(1f, 0f),
        EdgeSlot.Left => new(0f, 0.5f),
        EdgeSlot.Right => new(1f, 0.5f),
        EdgeSlot.BottomLeft => new(0f, 1f),
        EdgeSlot.Bottom => new(0.5f, 1f),
        _ => new(1f, 1f),
    };

    // Where a piece of this size stands when kept in a slot. It is held on the screen, whatever the screen has become.
    public static ScreenBox Place(KeptSlot kept, Vector2 size, ScreenBox screen, float scale)
    {
        var corner = screen.Min + (screen.Size - size) * PivotOf(kept.Slot) + new Vector2(kept.X, kept.Y) * scale;
        return ScreenBox.At(Vector2.Clamp(corner, screen.Min, Vector2.Max(screen.Min, screen.Max - size)), size);
    }

    // The slot a piece was let go nearest, and its offset from it.
    public static KeptSlot Nearest(ScreenBox piece, ScreenBox screen, float scale)
    {
        var corner = Vector2.Clamp(piece.Min, screen.Min, Vector2.Max(screen.Min, screen.Max - piece.Size));
        var (nearest, offset) = (EdgeSlot.TopLeft, new Vector2(float.MaxValue));
        foreach (var slot in Enum.GetValues<EdgeSlot>())
        {
            var from = corner - (screen.Min + (screen.Size - piece.Size) * PivotOf(slot));
            if (from.LengthSquared() < offset.LengthSquared())
            {
                (nearest, offset) = (slot, from);
            }
        }

        var unscaled = offset / MathF.Max(scale, 0.01f);
        return new KeptSlot(nearest, unscaled.X, unscaled.Y);
    }

    public static bool IsInTheWay(ScreenBox place, IReadOnlyList<ScreenBox> hud)
    {
        var covered = 0f;
        foreach (var part in hud)
        {
            var shared = place.Shared(part);
            if (shared > 0f && shared >= part.Area * TooMuchOfTheHud)
            {
                return true;
            }

            covered += shared;
        }

        return place.Area > 0f && covered >= place.Area * TooMuchOfThePiece;
    }

    // The places a piece may stand, in the order they are tried: its home, then steps in from the edge by its own depth,
    // then the same again at each step along the edge, nearest first. A corner piece steps along only towards the middle.
    public static IEnumerable<ScreenBox> Candidates(ScreenBox home, EdgeSlot slot, ScreenBox screen, float gap)
    {
        var pivot = PivotOf(slot);
        var sideways = slot is EdgeSlot.Left or EdgeSlot.Right;
        var inward = sideways ? new Vector2(pivot.X < 0.5f ? 1f : -1f, 0f) : new Vector2(0f, pivot.Y < 0.5f ? 1f : -1f);
        var along = sideways ? Vector2.UnitY : Vector2.UnitX;
        var depth = MathF.Abs(Vector2.Dot(home.Size, inward)) + gap;
        var stride = MathF.Max(MathF.Abs(Vector2.Dot(home.Size, along)) / 2f, gap);
        var furthest = MathF.Abs(Vector2.Dot(screen.Size, inward)) * FurthestInward;
        var alongPivot = sideways ? pivot.Y : pivot.X;
        var reach = (int)MathF.Ceiling(MathF.Abs(Vector2.Dot(screen.Size, along)) / stride);
        if (depth <= gap || !float.IsFinite(depth))
        {
            yield return home;
            yield break;
        }

        for (var step = 0; step <= reach; step++)
        {
            float[] directions = step == 0 ? [0f] : [1f, -1f];
            foreach (var direction in directions)
            {
                if ((direction > 0f && alongPivot > 0.5f) || (direction < 0f && alongPivot < 0.5f))
                {
                    continue;
                }

                for (var deep = 0; deep * depth <= furthest; deep++)
                {
                    var place = home.Moved(along * (direction * step * stride) + inward * (deep * depth));
                    if (place.IsWithin(screen) || (step == 0 && deep == 0))
                    {
                        yield return place;
                    }
                }
            }
        }
    }

    // The first place clear of the game's HUD and of the other pieces. With none, home: the host's hand can still move it.
    public static ScreenBox Clear(ScreenBox home, EdgeSlot slot, ScreenBox screen, IReadOnlyList<ScreenBox> hud, IReadOnlyList<ScreenBox> others, float gap)
    {
        foreach (var place in Candidates(home, slot, screen, gap))
        {
            if (!IsInTheWay(place, hud) && !others.Any(place.Meets))
            {
                return place;
            }
        }

        return home;
    }

    // The tallest clear stretch of a column of the screen between two heights, for a drawer to stand in: what reaches
    // into the column ends the stretch, with a gap left before it. Null when nothing as tall as asked is clear.
    public static (float From, float To)? ClearSpan(float from, float to, float left, float right, IEnumerable<ScreenBox> inTheWay, float gap, float shortest)
    {
        var blocked = inTheWay
            .Where(box => box.Max.X > left && box.Min.X < right && box.Max.Y > from && box.Min.Y < to)
            .OrderBy(box => box.Min.Y);
        (float From, float To)? tallest = null;
        var clearFrom = from;
        foreach (var box in blocked)
        {
            tallest = Taller(tallest, (clearFrom, box.Min.Y - gap));
            clearFrom = MathF.Max(clearFrom, box.Max.Y + gap);
        }

        tallest = Taller(tallest, (clearFrom, to));
        return tallest is { } span && span.To - span.From >= shortest ? span : null;
    }

    private static (float From, float To)? Taller((float From, float To)? one, (float From, float To) other) =>
        one is { } kept && kept.To - kept.From >= other.To - other.From ? kept : other;
}

// The game's HUD as the pieces of World-first see it. What is read from the game is believed only once it has stood
// for a second, so a part of the HUD that flickers, or is being dragged about, moves nothing. A piece moves once, when
// the change has settled. The first reading, and the HUD being hidden, are believed at once.
public sealed class SettledHud
{
    public const long PatienceMs = 1000;

    private const float Slack = 2f;

    private IReadOnlyList<ScreenBox> waiting = [];
    private long waitingSince;
    private bool believesAtOnce = true;

    public IReadOnlyList<ScreenBox> Boxes { get; private set; } = [];

    // Counts up each time what is believed changes, for whoever must think again.
    public int Version { get; private set; }

    public void Follow(IReadOnlyList<ScreenBox> seen, long nowMs)
    {
        if (Same(seen, Boxes))
        {
            (waiting, believesAtOnce) = (Boxes, false);
        }
        else if (believesAtOnce || (Same(seen, waiting) && nowMs - waitingSince >= PatienceMs))
        {
            Believe([.. seen]);
        }
        else if (!Same(seen, waiting))
        {
            (waiting, waitingSince) = ([.. seen], nowMs);
        }
    }

    // The HUD is hidden, or is not to be kept clear of: nothing is in the way, and what comes back is believed at once.
    public void Clear()
    {
        if (Boxes.Count > 0)
        {
            Believe([]);
        }

        believesAtOnce = true;
    }

    private void Believe(IReadOnlyList<ScreenBox> seen)
    {
        (Boxes, waiting, believesAtOnce) = (seen, seen, false);
        Version++;
    }

    private static bool Same(IReadOnlyList<ScreenBox> one, IReadOnlyList<ScreenBox> other)
    {
        if (one.Count != other.Count)
        {
            return false;
        }

        for (var index = 0; index < one.Count; index++)
        {
            if (Vector2.Distance(one[index].Min, other[index].Min) > Slack || Vector2.Distance(one[index].Max, other[index].Max) > Slack)
            {
                return false;
            }
        }

        return true;
    }
}

// How far one piece stands from its home to keep clear of the game's HUD. It thinks again only when the HUD has
// changed or its own place has become bad, so a piece that grows or shrinks does not hop between two places.
public sealed class SteppingAside
{
    private Vector2 aside;
    private int thoughtFor = -1;

    public Vector2 Follow(ScreenBox home, EdgeSlot slot, ScreenBox screen, SettledHud hud, IReadOnlyList<ScreenBox> others, float gap)
    {
        if (hud.Version != thoughtFor)
        {
            (aside, thoughtFor) = (Vector2.Zero, hud.Version);
        }

        if (home.Area <= 0f)
        {
            return aside;
        }

        var place = home.Moved(aside);
        if (EdgeSlots.IsInTheWay(place, hud.Boxes) || (aside != Vector2.Zero && !place.IsWithin(screen)))
        {
            aside = EdgeSlots.Clear(home, slot, screen, hud.Boxes, others, gap).Min - home.Min;
        }

        return aside;
    }
}
