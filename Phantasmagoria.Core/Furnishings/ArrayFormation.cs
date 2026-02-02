using System.Numerics;

namespace Phantasmagoria.Core.Furnishings;

// Where the copies of one placed item go. The item itself is the first of the count and is not returned.
// A heading of 0 degrees runs along +Z, 90 along +X.
public static class ArrayFormation
{
    private const float RadiansPerDegree = MathF.PI / 180f;

    public static IEnumerable<Placement> Line(Placement first, int count, float spacing, float headingDegrees)
    {
        var step = Heading(headingDegrees) * spacing;
        return Enumerable.Range(1, Math.Max(count - 1, 0)).Select(index => first with { Position = first.Position + step * index });
    }

    // The item sits on the ring, whose centre lies one radius away along the heading.
    public static IEnumerable<Placement> Circle(Placement first, int count, float radius, float headingDegrees, bool turningWithTheRing)
    {
        var centre = first.Position + Heading(headingDegrees) * radius;
        for (var index = 1; index < count; index++)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, index * MathF.Tau / count);
            yield return first with
            {
                Position = centre + Vector3.Transform(first.Position - centre, turn),
                Rotation = turningWithTheRing ? Quaternion.Normalize(turn * first.Rotation) : first.Rotation,
            };
        }
    }

    // The item is one corner. Rows run along the heading and fill to the right of it.
    public static IEnumerable<Placement> Grid(Placement first, int count, float spacing, float headingDegrees)
    {
        var side = (int)Math.Ceiling(Math.Sqrt(Math.Max(count, 0)));
        var along = Heading(headingDegrees) * spacing;
        var across = Heading(headingDegrees + 90f) * spacing;
        for (var index = 1; index < count; index++)
        {
            yield return first with { Position = first.Position + along * (index % side) + across * (index / side) };
        }
    }

    private static Vector3 Heading(float degrees) =>
        Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * RadiansPerDegree));
}
