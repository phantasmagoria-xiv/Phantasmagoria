using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lights;

// A ready-made arrangement: coloured spots hung at one point, fanned out and tilted down, turning together about the upright.
// They turn once every two bars of the stage's tempo, and once every eight seconds where it keeps none. Nothing in it changes brightness.
public static class DiscoBall
{
    public const string Name = "Disco ball";
    public const int FewestSpots = 3;
    public const int UsualSpots = 6;
    public const int MostSpots = 12;

    private const float TiltBelowLevelDegrees = 35f;
    private const float SecondsPerTurnWithoutATempo = 8f;

    private static readonly LightLook Spot = new(Vector3.One, Intensity: 9f, Range: 14f, FalloffFactor: 1f, ConeAngleDegrees: 12f);

    public static Scene At(Vector3 centre, Func<Guid> newId, int spots = UsualSpots)
    {
        var count = Math.Clamp(spots, FewestSpots, MostSpots);
        var turning = new Motion(MotionKind.Spin, CyclesPerSecond: 1f / SecondsPerTurnWithoutATempo, Every: new BeatSpan(BeatUnit.Bars, 2f));
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, TiltBelowLevelDegrees * MathF.PI / 180f);

        return Scene.Empty with
        {
            Lights = Enumerable.Range(0, count)
                .Select(spot => new SceneLight(
                    newId(),
                    LightShape.Spot,
                    Spot with { Color = Hue((float)spot / count) },
                    centre,
                    Rotation: Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * spot / count) * tilt),
                    Group: Name)
                {
                    Motion = turning,
                })
                .ToImmutableList(),
        };
    }

    private static Vector3 Hue(float turn)
    {
        float Part(float offset) => Math.Clamp(MathF.Abs((turn + offset) % 1f * 6f - 3f) - 1f, 0f, 1f);
        return new Vector3(Part(0f), Part(2f / 3f), Part(1f / 3f));
    }
}
