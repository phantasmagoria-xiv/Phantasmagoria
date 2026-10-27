using System.Numerics;

namespace Phantasmagoria.Core.Studio;

// The game's camera: turned by yaw and pitch about the point above the player it looks at, and how far back it stands.
public readonly record struct CameraAim(float Yaw, float Pitch, float Distance);

public readonly record struct CameraReach(float NearestDistance, float FarthestDistance, float LowestPitch, float HighestPitch, float FieldOfView);

// Outside group pose the camera always looks at the player, so a selection is framed by standing the camera on the
// line from the selection through that point, far enough back for the selection to fit.
public static class CameraFraming
{
    private const float Room = 1.3f;
    private const float TooCloseToTurn = 0.5f;

    public static CameraAim Framing(Vector3 lookAt, CameraAim current, CameraReach reach, Vector3 centre, float radius)
    {
        var away = lookAt - centre;
        var level = new Vector2(away.X, away.Z).Length();
        var yaw = level < TooCloseToTurn ? current.Yaw : MathF.Atan2(away.X, away.Z);
        var pitch = away.Length() < TooCloseToTurn ? current.Pitch : Math.Clamp(-MathF.Atan2(away.Y, level), reach.LowestPitch, reach.HighestPitch);
        var needed = radius * Room / MathF.Tan(reach.FieldOfView / 2f) - away.Length();
        return new CameraAim(yaw, pitch, Math.Clamp(needed, reach.NearestDistance, reach.FarthestDistance));
    }

    // The point looked at stands above the player. Walls may have pulled the camera in, so it is found along the camera's
    // own line rather than from its set distance.
    public static Vector3 LookAt(Vector3 camera, Vector3 player, float pitch) =>
        new(player.X, camera.Y + MathF.Tan(pitch) * new Vector2(camera.X - player.X, camera.Z - player.Z).Length(), player.Z);

    public static Vector3 Offset(CameraAim aim) =>
        aim.Distance * new Vector3(MathF.Sin(aim.Yaw) * MathF.Cos(aim.Pitch), -MathF.Sin(aim.Pitch), MathF.Cos(aim.Yaw) * MathF.Cos(aim.Pitch));
}
