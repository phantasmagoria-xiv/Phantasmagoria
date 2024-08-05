using System.Numerics;

namespace Phantasmagoria.Core.Furnishings;

public readonly record struct Placement(Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    public static Placement At(Vector3 position) => new(position, Quaternion.Identity, Vector3.One);
}
