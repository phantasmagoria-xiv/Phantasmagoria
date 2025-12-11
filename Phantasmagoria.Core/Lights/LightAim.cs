using System.Numerics;

namespace Phantasmagoria.Core.Lights;

public static class LightAim
{
    public static readonly Quaternion Down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
}
