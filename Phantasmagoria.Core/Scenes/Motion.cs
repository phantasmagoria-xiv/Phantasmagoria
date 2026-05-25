using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Core.Scenes;

public enum MotionKind
{
    Still,
    Orbit,
    Bob,
    Spin,
    Path,
}

// How an item moves about its resting place, the place it is given in the scene.
// Orbit circles the point at Centre from the resting place, level with the floor, turning the item as it goes.
// Bob rises and falls by Height. Spin turns the item where it stands, about the upright.
// Path walks at a steady pace from the resting place through each of Points, measured from it, and back.
// Phase is how far through its cycle the item starts, so items sharing a motion can be spread along it.
public sealed record Motion(
    MotionKind Kind,
    float CyclesPerSecond = 0f,
    BeatSpan Every = default,
    float Phase = 0f,
    bool Reversed = false,
    Vector3 Centre = default,
    float Height = 0f,
    ImmutableList<Vector3>? Points = null)
{
    public const float FastestCyclesPerSecond = 2f;
    public const float FarthestFromRest = 40f;
    public const int MostPoints = 16;
    public const int MostMovingFurnishings = 64;

    [JsonIgnore]
    public bool Moves => Kind switch
    {
        MotionKind.Orbit => Centre != Vector3.Zero,
        MotionKind.Bob => Height != 0f,
        MotionKind.Spin => true,
        MotionKind.Path => Points is { Count: > 0 },
        _ => false,
    };

    // A motion read from outside is brought within what may be played, or dropped when it cannot be.
    public static Motion? Sound(Motion? read)
    {
        if (read is null || !Enum.IsDefined(read.Kind) || read.Kind == MotionKind.Still)
        {
            return null;
        }

        var points = (read.Points ?? []).Where(IsFinite).Take(MostPoints).Select(Near).ToImmutableList();
        var sound = new Motion(
            read.Kind,
            float.IsFinite(read.CyclesPerSecond) ? Math.Clamp(read.CyclesPerSecond, 0f, FastestCyclesPerSecond) : 0f,
            BeatSpan.Sound(read.Every.Unit, read.Every.Count),
            float.IsFinite(read.Phase) ? read.Phase - MathF.Floor(read.Phase) : 0f,
            read.Reversed,
            read.Kind == MotionKind.Orbit && IsFinite(read.Centre) ? Near(read.Centre) : default,
            read.Kind == MotionKind.Bob && float.IsFinite(read.Height) ? Math.Clamp(read.Height, -FarthestFromRest, FarthestFromRest) : 0f,
            read.Kind == MotionKind.Path && points.Count > 0 ? points : null);
        return sound.Moves ? sound : null;
    }

    public Placement At(Placement rest, Tempo? tempo, double seconds)
    {
        var cycles = Cadence.CyclesAt(seconds, CyclesPerSecond, Every, tempo, FastestCyclesPerSecond);
        return AtCycle(rest, Reversed ? -cycles : cycles);
    }

    public Placement AtCycle(Placement rest, double cycles)
    {
        var through = cycles + Phase;
        var turn = (float)(through - Math.Floor(through));
        if (!float.IsFinite(turn))
        {
            return rest;
        }

        switch (Kind)
        {
            case MotionKind.Orbit:
                var swing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.Tau);
                return rest with
                {
                    Position = rest.Position + Centre - Vector3.Transform(Centre, swing),
                    Rotation = Quaternion.Normalize(swing * rest.Rotation),
                };

            case MotionKind.Bob:
                return rest with { Position = rest.Position + Vector3.UnitY * (Height * MathF.Sin(turn * MathF.Tau)) };

            case MotionKind.Spin:
                return rest with { Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.Tau) * rest.Rotation) };

            case MotionKind.Path when Points is { Count: > 0 } points:
                return rest with { Position = rest.Position + Along(points, turn) };

            default:
                return rest;
        }
    }

    // Turning a group turns the shape of its members' motions with it.
    public Motion Turned(Quaternion turn) => this with
    {
        Centre = Vector3.Transform(Centre, turn),
        Points = Points?.ConvertAll(point => Vector3.Transform(point, turn)),
    };

    public bool Equals(Motion? other) =>
        other is not null
        && Kind == other.Kind
        && CyclesPerSecond == other.CyclesPerSecond
        && Every == other.Every
        && Phase == other.Phase
        && Reversed == other.Reversed
        && Centre == other.Centre
        && Height == other.Height
        && (Points ?? []).SequenceEqual(other.Points ?? []);

    public override int GetHashCode() => HashCode.Combine(Kind, CyclesPerSecond, Every, Phase, Reversed, Centre, Height, Points?.Count ?? 0);

    private static Vector3 Along(ImmutableList<Vector3> points, float turn)
    {
        var total = 0f;
        var from = Vector3.Zero;
        foreach (var point in points)
        {
            total += Vector3.Distance(from, point);
            from = point;
        }

        total += from.Length();
        if (total <= 0f)
        {
            return Vector3.Zero;
        }

        var walked = turn * total;
        from = Vector3.Zero;
        for (var index = 0; index <= points.Count; index++)
        {
            var to = index < points.Count ? points[index] : Vector3.Zero;
            var leg = Vector3.Distance(from, to);
            if (walked <= leg && leg > 0f)
            {
                return Vector3.Lerp(from, to, walked / leg);
            }

            walked -= leg;
            from = to;
        }

        return Vector3.Zero;
    }

    private static bool IsFinite(Vector3 vector) => float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private static Vector3 Near(Vector3 offset) => Vector3.Clamp(offset, new Vector3(-FarthestFromRest), new Vector3(FarthestFromRest));
}
