using System.Numerics;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Environment;

public enum ZoneShape
{
    Sphere,
    Box,
}

// The same limits Lantern holds a stage's zones to.
public static class ZoneLimits
{
    public const int Zones = 16;
    public const float SmallestExtent = 0.25f;
    public const float LargestExtent = 60f;
    public const float LongestFalloff = 30f;
    public const float FarthestCoordinate = 4000f;
}

// A part of the stage with a look of its own. Each player's plugin weighs it by where that player stands:
// whole inside the shape, nothing once the falloff has run out, and a smooth ramp between the two.
// The extent is how far the zone reaches from its middle along each side. A sphere's radius is the first of the three.
// A zone stands upright and is only ever turned about the upright axis.
public sealed record Zone(
    Guid Id,
    ZoneShape Shape,
    Vector3 Centre,
    Vector3 Extent,
    float Falloff,
    EnvironmentOverride Look,
    float TurnRadians = 0f,
    string? Group = null)
{
    public const float UsualRadius = 4f;
    public const float UsualFalloff = 3f;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Tag { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    // How strongly the zone is laid on: its weight wherever anyone stands is scaled by it. At 0 it is off.
    public float Strength { get; init; } = 1f;

    [JsonIgnore]
    public bool IsFelt => Strength > 0f && !Look.IsEmpty;

    [JsonIgnore]
    public float Radius => Extent.X;

    [JsonIgnore]
    public Quaternion Turn => Quaternion.CreateFromAxisAngle(Vector3.UnitY, TurnRadians);

    public static Zone At(Guid id, Vector3 centre, ZoneShape shape = ZoneShape.Sphere) =>
        new(id, shape, centre, new Vector3(UsualRadius), UsualFalloff, EnvironmentOverride.Nothing);

    public static float TurnOf(Quaternion rotation)
    {
        var facing = Vector3.Transform(Vector3.UnitZ, rotation);
        var turn = MathF.Atan2(facing.X, facing.Z);
        return float.IsFinite(turn) ? turn : 0f;
    }

    // How far outside the shape a place is: nothing inside it or on its surface.
    public float DistanceOutside(Vector3 position)
    {
        var fromTheMiddle = position - Centre;
        if (Shape == ZoneShape.Sphere)
        {
            return Math.Max(fromTheMiddle.Length() - Radius, 0f);
        }

        var alongItsSides = Vector3.Transform(fromTheMiddle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -TurnRadians));
        return Vector3.Max(Vector3.Abs(alongItsSides) - Extent, Vector3.Zero).Length();
    }

    public float WeightAt(Vector3 position)
    {
        var outside = DistanceOutside(position);
        if (outside <= 0f)
        {
            return Strength;
        }

        if (!(outside < Falloff))
        {
            return 0f;
        }

        var remaining = 1f - outside / Falloff;
        return remaining * remaining * (3f - 2f * remaining) * Strength;
    }

    // The zone as Lantern would accept it, or nothing when it stands nowhere a zone can.
    public Zone? WithinLimits()
    {
        var isPlaced = Id != Guid.Empty
            && Enum.IsDefined(Shape)
            && Look is not null
            && float.IsFinite(Centre.X + Centre.Y + Centre.Z)
            && Vector3.Abs(Centre) is var reach && Math.Max(reach.X, Math.Max(reach.Y, reach.Z)) <= ZoneLimits.FarthestCoordinate;
        if (!isPlaced)
        {
            return null;
        }

        var extent = Shape == ZoneShape.Sphere ? new Vector3(Sized(Extent.X)) : new Vector3(Sized(Extent.X), Sized(Extent.Y), Sized(Extent.Z));
        var falloff = float.IsFinite(Falloff) ? Math.Clamp(Falloff, 0f, ZoneLimits.LongestFalloff) : UsualFalloff;
        var turn = float.IsFinite(TurnRadians) ? MathF.IEEERemainder(TurnRadians, MathF.Tau) : 0f;
        var strength = float.IsFinite(Strength) ? Math.Clamp(Strength, 0f, 1f) : 1f;
        var look = Look!.WithWeatherEffectsTidied();
        return extent == Extent && falloff == Falloff && turn == TurnRadians && strength == Strength && ReferenceEquals(look, Look)
            ? this
            : this with { Extent = extent, Falloff = falloff, TurnRadians = turn, Strength = strength, Look = look };
    }

    private static float Sized(float extent) =>
        float.IsFinite(extent) ? Math.Clamp(Math.Abs(extent), ZoneLimits.SmallestExtent, ZoneLimits.LargestExtent) : UsualRadius;
}
