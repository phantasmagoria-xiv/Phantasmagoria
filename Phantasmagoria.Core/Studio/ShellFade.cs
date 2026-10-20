using System.Numerics;

namespace Phantasmagoria.Core.Studio;

// What World-first does while the camera turns.
public enum ShellFading
{
    ALittle,
    Stay,
    Away,
}

// How a piece of World-first takes the fade: with the shell, as the console that is read during a show, or not at all.
public enum FadeKind
{
    Shell,
    Console,
    Never,
}

// World-first fades while the camera turns and returns a quarter of a second after it stops. Walking moves the camera
// and does not turn it, so walking fades nothing. With less motion the fade is one step and back.
public sealed class ShellFade
{
    public const float ALittle = 0.55f;
    public const float Away = 1f / 6f;
    public const float LeastOfTheConsole = 0.6f;
    public const long ReturnsAfterMs = 250;

    private const float LeastTurn = 0.0004f;
    private const float Rate = 12f;

    private Vector3? looked;
    private long? turnedAt;

    public float Strength { get; private set; } = 1f;

    // Once a frame, with the game's view matrix, or none when there is no camera to read.
    public void Follow(Matrix4x4? view, long nowMs, float seconds, ShellFading fading, bool lessMotion)
    {
        Vector3? looks = view is { } seen ? new Vector3(seen.M13, seen.M23, seen.M33) : null;
        if (looks is { } now && looked is { } before && Vector3.Distance(now, before) > LeastTurn)
        {
            turnedAt = nowMs;
        }

        looked = looks;
        var isTurning = turnedAt is { } at && nowMs - at < ReturnsAfterMs;
        var wanted = fading == ShellFading.Stay || !isTurning ? 1f
            : fading == ShellFading.ALittle || lessMotion ? ALittle
            : Away;
        var next = lessMotion ? wanted : Strength + (wanted - Strength) * (1f - MathF.Exp(-MathF.Max(seconds, 0f) * Rate));
        Strength = MathF.Abs(next - wanted) < 0.01f ? wanted : next;
    }

    public float Of(FadeKind kind) => kind switch
    {
        FadeKind.Never => 1f,
        FadeKind.Console => MathF.Max(Strength, LeastOfTheConsole),
        _ => Strength,
    };
}

// The letters X, Y and Z at the handle's axes, so the three are told apart without their colours. The handle is drawn
// a tenth of the view wide whatever its distance, and the letters are placed by the same measure.
public static class HandleLetters
{
    public const float HandleSize = 0.1f;
    public const float PastTheTip = 1.18f;
    public const float OutsideTheRing = 1.1f;

    public static readonly IReadOnlyList<string> Names = ["X", "Y", "Z"];

    // Where each letter stands, from -1 to 1 across the view and up it. None for an axis behind the camera.
    public static Vector2?[] AtTheTips(Matrix4x4 view, Matrix4x4 projection, Vector3 origin, Quaternion axes, float aspect)
    {
        var both = view * projection;
        return Reach(view, both, origin, aspect) is { } reach
            ? [.. Axes(axes).Select(axis => Seen(both, origin + axis * reach * PastTheTip))]
            : [null, null, null];
    }

    // A ring is drawn round its axis. Its letter stands at the end of the ring as the camera sees it, where no other ring ends.
    public static Vector2?[] OnTheRings(Matrix4x4 view, Matrix4x4 projection, Vector3 origin, Quaternion axes, float aspect)
    {
        var both = view * projection;
        if (Reach(view, both, origin, aspect) is not { } reach || !Matrix4x4.Invert(view, out var camera))
        {
            return [null, null, null];
        }

        var towards = camera.Translation - origin;
        var (right, up) = (new Vector3(view.M11, view.M21, view.M31), new Vector3(view.M12, view.M22, view.M32));
        return
        [
            .. Axes(axes).Select(axis =>
            {
                var along = Vector3.Cross(axis, towards);
                var end = along.Length() > towards.Length() * 0.05f ? Vector3.Normalize(along) : Vector3.Normalize(right + up);
                return Seen(both, origin + end * reach * OutsideTheRing);
            }),
        ];
    }

    // Points round the rings and the outer ring that turns about the view, from -1 to 1 like the letters.
    public static IEnumerable<Vector2> AroundTheRings(Matrix4x4 view, Matrix4x4 projection, Vector3 origin, Quaternion axes, float aspect)
    {
        var both = view * projection;
        if (Reach(view, both, origin, aspect) is not { } reach)
        {
            yield break;
        }

        foreach (var axis in Axes(axes))
        {
            var across = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var along = Vector3.Cross(axis, across);
            for (var step = 0; step < 24; step++)
            {
                var angle = step * MathF.Tau / 24f;
                if (Seen(both, origin + (across * MathF.Cos(angle) + along * MathF.Sin(angle)) * reach * OuterRing) is { } seen)
                {
                    yield return seen;
                }
            }
        }
    }

    private const float OuterRing = 1.25f;

    private static Vector3[] Axes(Quaternion axes) =>
        [Vector3.Transform(Vector3.UnitX, axes), Vector3.Transform(Vector3.UnitY, axes), Vector3.Transform(Vector3.UnitZ, axes)];

    // How long in the world a tenth of the view is, at the handle.
    private static float? Reach(Matrix4x4 view, Matrix4x4 both, Vector3 origin, float aspect)
    {
        var right = new Vector3(view.M11, view.M21, view.M31);
        if (Seen(both, origin) is not { } here || Seen(both, origin + right) is not { } there)
        {
            return null;
        }

        var across = there - here;
        var length = new Vector2(across.X, across.Y / MathF.Max(aspect, 0.01f)).Length();
        return length > 1e-6f ? HandleSize / length : null;
    }

    private static Vector2? Seen(Matrix4x4 both, Vector3 point)
    {
        var clip = Vector4.Transform(new Vector4(point, 1f), both);
        return clip.W > 1e-4f ? new Vector2(clip.X / clip.W, clip.Y / clip.W) : null;
    }
}
