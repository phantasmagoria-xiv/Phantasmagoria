using System.Numerics;

namespace Phantasmagoria.Core.Stages;

public enum AnchorShape
{
    Circle,
    Square,
    Rectangle,
}

public enum AnchorSize
{
    Small,
    Medium,
    Large,
}

// Where a Projection Anchor's stage reaches: one of a few fixed shapes and sizes, never a free number, turned about the
// upright axis in steps. Squares and rectangles turn. A circle needs none. A rectangle's long side runs along its own X.
public readonly record struct AnchorFootprint
{
    public const int TurnStep = 15;
    public const int FullTurn = 360;

    private AnchorFootprint(AnchorShape shape, AnchorSize size, int rotation) => (Shape, Size, Rotation) = (shape, size, rotation);

    public AnchorShape Shape { get; }

    public AnchorSize Size { get; }

    // Degrees, 0 to 345 in steps of 15.
    public int Rotation { get; }

    public static AnchorFootprint? Of(AnchorShape shape, AnchorSize size, int rotation = 0) =>
        Enum.IsDefined(shape) && Enum.IsDefined(size) && IsATurn(rotation) && (shape != AnchorShape.Circle || rotation == 0)
            ? new AnchorFootprint(shape, size, rotation)
            : null;

    public static AnchorFootprint Circle(AnchorSize size) => new(AnchorShape.Circle, size, 0);

    public static bool IsATurn(int rotation) => rotation is >= 0 and < FullTurn && rotation % TurnStep == 0;

    public bool Turns => Shape != AnchorShape.Circle;

    // Half the width (along its own X) and half the depth (along its own Z). For a circle, the radius both ways.
    public Vector2 Half => (Shape, Size) switch
    {
        (AnchorShape.Circle, AnchorSize.Small) => new(7f, 7f),
        (AnchorShape.Circle, AnchorSize.Medium) => new(13f, 13f),
        (AnchorShape.Circle, _) => new(20f, 20f),
        (AnchorShape.Square, AnchorSize.Small) => new(6.5f, 6.5f),
        (AnchorShape.Square, AnchorSize.Medium) => new(11.5f, 11.5f),
        (AnchorShape.Square, _) => new(16.5f, 16.5f),
        (_, AnchorSize.Small) => new(10f, 5f),
        (_, AnchorSize.Medium) => new(17f, 8.5f),
        _ => new(23f, 11.5f),
    };

    // How far above and below the anchor the stage reaches.
    public float HeightBand => Size switch
    {
        AnchorSize.Small => 7f,
        AnchorSize.Medium => 10f,
        _ => 13f,
    };

    // The environment fades in over this much just inside the outline.
    public float Fade => Size switch
    {
        AnchorSize.Small => 3f,
        AnchorSize.Medium => 5f,
        _ => 7f,
    };

    // The farthest any part of the outline lies from the anchor.
    public float Reach => Shape == AnchorShape.Circle ? Half.X : Half.Length();

    public float Turn => Rotation * MathF.PI / 180f;

    public AnchorFootprint TurnedBy(int steps) =>
        Turns ? new AnchorFootprint(Shape, Size, ((Rotation + steps * TurnStep) % FullTurn + FullTurn) % FullTurn) : this;

    public AnchorFootprint Resized(AnchorShape shape, AnchorSize size) => Of(shape, size, shape == AnchorShape.Circle ? 0 : Rotation) ?? this;

    // Across and along the footprint, from its anchor.
    public Vector2 Local(Vector3 anchor, Vector3 point)
    {
        var (dx, dz) = (point.X - anchor.X, point.Z - anchor.Z);
        var (sin, cos) = MathF.SinCos(Turn);
        return new Vector2(cos * dx - sin * dz, sin * dx + cos * dz);
    }

    public Vector3 World(Vector3 anchor, Vector2 local)
    {
        var (sin, cos) = MathF.SinCos(Turn);
        return new Vector3(anchor.X + cos * local.X + sin * local.Y, anchor.Y, anchor.Z - sin * local.X + cos * local.Y);
    }

    // How far inside the outline a point stands, seen from above: negative outside it.
    public float InsideBy(Vector3 anchor, Vector3 point)
    {
        var local = Local(anchor, point);
        if (Shape == AnchorShape.Circle)
        {
            return Half.X - local.Length();
        }

        var beyond = Vector2.Abs(local) - Half;
        return beyond.X <= 0f && beyond.Y <= 0f ? -MathF.Max(beyond.X, beyond.Y) : -Vector2.Max(beyond, Vector2.Zero).Length();
    }

    public bool HoldsOnTheGround(Vector3 anchor, Vector3 point, float margin = 0f) => InsideBy(anchor, point) >= -margin;

    public bool Holds(Vector3 anchor, Vector3 point, float margin = 0f) =>
        HoldsOnTheGround(anchor, point, margin) && MathF.Abs(point.Y - anchor.Y) <= HeightBand + margin;

    // Full strength once the fade's width inside the outline, nothing outside it, and eased in between.
    public float WeightAt(Vector3 anchor, Vector3 point)
    {
        var inside = InsideBy(anchor, point);
        if (inside <= 0f || MathF.Abs(point.Y - anchor.Y) > HeightBand)
        {
            return 0f;
        }

        if (inside >= Fade)
        {
            return 1f;
        }

        var reached = inside / Fade;
        return reached * reached * (3f - 2f * reached);
    }

    // The outline at the anchor's height, closed by joining the last point to the first.
    public IReadOnlyList<Vector3> OutlinePoints(Vector3 anchor, int segments = 48)
    {
        if (Shape == AnchorShape.Circle)
        {
            var (count, radius) = (Math.Max(segments, 8), Half.X);
            return [.. Enumerable.Range(0, count).Select(step =>
            {
                var (sin, cos) = MathF.SinCos(step * MathF.Tau / count);
                return new Vector3(anchor.X + cos * radius, anchor.Y, anchor.Z + sin * radius);
            })];
        }

        var half = Half;
        return [World(anchor, new(-half.X, -half.Y)), World(anchor, new(half.X, -half.Y)), World(anchor, new(half.X, half.Y)), World(anchor, new(-half.X, half.Y))];
    }

    // Whether two footprints share any ground, seen from above. Outlines that only touch do not overlap.
    public static bool Overlap(AnchorFootprint first, Vector3 firstAt, AnchorFootprint second, Vector3 secondAt)
    {
        var apart = new Vector2(secondAt.X - firstAt.X, secondAt.Z - firstAt.Z);
        if (apart.Length() >= first.Reach + second.Reach)
        {
            return false;
        }

        return (first.Shape, second.Shape) switch
        {
            (AnchorShape.Circle, AnchorShape.Circle) => apart.Length() < first.Half.X + second.Half.X,
            (AnchorShape.Circle, _) => second.InsideBy(secondAt, firstAt) > -first.Half.X,
            (_, AnchorShape.Circle) => first.InsideBy(firstAt, secondAt) > -second.Half.X,
            _ => !first.AxesOf().Concat(second.AxesOf()).Any(axis => SeparatesAlong(axis, first, firstAt, second, secondAt)),
        };
    }

    // The footprint's own X and Z, as directions on the ground.
    private IEnumerable<Vector2> AxesOf()
    {
        var (sin, cos) = MathF.SinCos(Turn);
        yield return new Vector2(cos, -sin);
        yield return new Vector2(sin, cos);
    }

    private float ShadowAlong(Vector2 axis)
    {
        var (sin, cos) = MathF.SinCos(Turn);
        var across = new Vector2(cos, -sin);
        var along = new Vector2(sin, cos);
        return Half.X * MathF.Abs(Vector2.Dot(across, axis)) + Half.Y * MathF.Abs(Vector2.Dot(along, axis));
    }

    private static bool SeparatesAlong(Vector2 axis, AnchorFootprint first, Vector3 firstAt, AnchorFootprint second, Vector3 secondAt)
    {
        var apart = MathF.Abs(Vector2.Dot(new Vector2(secondAt.X - firstAt.X, secondAt.Z - firstAt.Z), axis));
        return apart >= first.ShadowAlong(axis) + second.ShadowAlong(axis);
    }
}

// Public anchors stand apart: their anchors at least this far from each other, and their outlines never sharing ground.
public static class AnchorSpacing
{
    public const float Least = 50f;

    public static float Between(Vector3 first, Vector3 second) => new Vector2(second.X - first.X, second.Z - first.Z).Length();

    public static bool AreFarEnough(AnchorFootprint first, Vector3 firstAt, AnchorFootprint second, Vector3 secondAt) =>
        Between(firstAt, secondAt) >= Least && !AnchorFootprint.Overlap(first, firstAt, second, secondAt);
}
