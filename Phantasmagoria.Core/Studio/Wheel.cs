using System.Numerics;

namespace Phantasmagoria.Core.Studio;

// The wheel under the pointer in World-first: eight wedges round a hub, counted clockwise from the top. The foot, the
// fifth, is the furthest from where the hand rests and is where Delete stands.
public static class Wheel
{
    public const int Wedges = 8;
    public const int Foot = 4;
    public const float Hub = 30f;
    public const float Rim = 98f;
    public const float SteadyCamera = 0.002f;

    private const float Each = MathF.Tau / Wedges;

    // Which wedge a point is on, given from the wheel's centre with down the screen as positive. None in the hub or past the rim.
    public static int? WedgeAt(Vector2 fromCentre, float hub, float rim)
    {
        var far = fromCentre.Length();
        if (far < hub || far > rim)
        {
            return null;
        }

        var clockwiseFromTheTop = MathF.Atan2(fromCentre.X, -fromCentre.Y);
        return (int)MathF.Floor((clockwiseFromTheTop + Each / 2f + MathF.Tau) / Each) % Wedges;
    }

    // The angle of a wedge's middle as the screen measures it: nought to the right, growing clockwise.
    public static float MiddleOf(int wedge) => wedge * Each - MathF.PI / 2f;

    public static float HalfAWedge => Each / 2f;

    public static Vector2 At(int wedge, float radius) => new Vector2(MathF.Cos(MiddleOf(wedge)), MathF.Sin(MiddleOf(wedge))) * radius;

    // The whole wheel stays in the view.
    public static Vector2 Held(Vector2 centre, float rim, ScreenBox screen) =>
        Vector2.Clamp(centre, screen.Min + new Vector2(rim), Vector2.Max(screen.Min + new Vector2(rim), screen.Max - new Vector2(rim)));

    // A right-click released where it was pressed opens the wheel. A right-drag turns the camera and does not. The game
    // holds the pointer still while the camera turns, so the click is also asked whether the camera looks where it did.
    public static bool Opens(bool clicked, Vector3 lookedWhenPressed, Vector3 looksNow) =>
        clicked && Vector3.Distance(lookedWhenPressed, looksNow) <= SteadyCamera;
}
