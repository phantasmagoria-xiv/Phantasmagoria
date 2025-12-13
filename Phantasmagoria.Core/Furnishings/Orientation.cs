using System.Numerics;

namespace Phantasmagoria.Core.Furnishings;

// Degrees, applied yaw (about the vertical axis) first, then pitch, then roll.
public readonly record struct Orientation(float Yaw, float Pitch, float Roll)
{
    private const float DegreesPerRadian = 180f / MathF.PI;

    public Quaternion ToQuaternion() => Quaternion.CreateFromYawPitchRoll(
        Yaw / DegreesPerRadian,
        Pitch / DegreesPerRadian,
        Roll / DegreesPerRadian);

    public static Orientation From(Quaternion rotation)
    {
        rotation = Quaternion.Normalize(rotation);
        var (x, y, z, w) = (rotation.X, rotation.Y, rotation.Z, rotation.W);

        var pitch = MathF.Asin(Math.Clamp(2f * (w * x - y * z), -1f, 1f));
        var yaw = MathF.Atan2(2f * (w * y + x * z), 1f - 2f * (x * x + y * y));
        var roll = MathF.Atan2(2f * (w * z + x * y), 1f - 2f * (x * x + z * z));

        return new Orientation(yaw * DegreesPerRadian, pitch * DegreesPerRadian, roll * DegreesPerRadian);
    }
}
