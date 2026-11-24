using System.Numerics;
using Phantasmagoria.Core.Studio;
using GameCameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;
using SceneCameraManager = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager;

namespace Phantasmagoria.Interop.Cameras;

internal readonly record struct CameraMatrices(Matrix4x4 View, Matrix4x4 Projection);

internal static unsafe class GameCamera
{
    private const float UsualNear = 0.1f;
    private const float UsualFar = 10_000f;
    private const float UsualFieldOfView = MathF.PI / 4f;

    public static CameraMatrices? Read()
    {
        var manager = SceneCameraManager.Instance();
        if (manager == null || manager->CameraIndex < 0 || manager->CameraIndex >= manager->Cameras.Length)
        {
            return null;
        }

        var camera = manager->CurrentCamera;
        if (camera == null || camera->RenderCamera == null)
        {
            return null;
        }

        return new CameraMatrices(Affine(camera->ViewMatrix), Projection(camera->RenderCamera));
    }

    // Where the camera stands in the world, from the inverse of where it looks.
    public static Vector3? Position() =>
        Read() is { } camera && Matrix4x4.Invert(camera.View, out var world) ? world.Translation : null;

    public static string Describe(Vector3 player)
    {
        var camera = GameCameraManager.Instance()->Camera;
        return $"H {camera->DirH:F3} V {camera->DirV:F3} D {camera->Distance:F2} offset {(Position() ?? default) - player}";
    }

    // Outside group pose: the camera turns to the selection and pulls back until it fits.
    public static bool Frame(Vector3 player, Vector3 centre, float radius)
    {
        var camera = GameCameraManager.Instance()->Camera;
        if (camera == null || Position() is not { } at)
        {
            return false;
        }

        var current = new CameraAim(camera->DirH, camera->DirV, camera->Distance);
        var reach = new CameraReach(camera->MinDistance, camera->MaxDistance, camera->DirVMin, camera->DirVMax, camera->FoV);
        var aim = CameraFraming.Framing(CameraFraming.LookAt(at, player, current.Pitch), current, reach, centre, radius);
        (camera->DirH, camera->DirV, camera->Distance) = (aim.Yaw, aim.Pitch, aim.Distance);
        return true;
    }

    private static Matrix4x4 Affine(Matrix4x4 view)
    {
        view.M14 = 0f;
        view.M24 = 0f;
        view.M34 = 0f;
        view.M44 = 1f;
        return view;
    }

    // The game's own matrix is reversed or infinite in depth, so only its screen scale is kept. Depth is rebuilt
    // as a standard finite perspective that maps near to 0 and far to 1.
    private static Matrix4x4 Projection(FFXIVClientStructs.FFXIV.Client.Graphics.Render.Camera* render)
    {
        var near = IsPositive(render->NearPlane) ? render->NearPlane : UsualNear;
        var far = render->FiniteFarPlane && IsPositive(render->FarPlane) && render->FarPlane > near ? render->FarPlane : MathF.Max(UsualFar, near * 1000f);
        var fieldOfView = IsPositive(render->FoV) && render->FoV < MathF.PI ? render->FoV : UsualFieldOfView;
        var aspect = IsPositive(render->AspectRatio) ? render->AspectRatio : 16f / 9f;

        var projection = Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView, aspect, near, far);

        Matrix4x4 game = render->ProjectionMatrix;
        if (IsPositive(game.M11) && IsPositive(game.M22))
        {
            projection.M11 = game.M11;
            projection.M22 = game.M22;
        }

        return projection;
    }

    private static bool IsPositive(float value) => float.IsFinite(value) && value > 0f;
}
