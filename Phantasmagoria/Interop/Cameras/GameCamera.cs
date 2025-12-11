// Matrix corrections ported from Ktisis (GPL-3.0, https://github.com/ktisis-tools/Ktisis).

using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace Phantasmagoria.Interop.Cameras;

internal readonly record struct CameraMatrices(Matrix4x4 View, Matrix4x4 Projection);

internal static unsafe class GameCamera
{
    public static CameraMatrices? Read()
    {
        var manager = CameraManager.Instance();
        var camera = manager == null ? null : manager->GetActiveCamera();
        if (camera == null || camera->CameraBase.SceneCamera.RenderCamera == null)
        {
            return null;
        }

        var view = camera->CameraBase.SceneCamera.ViewMatrix;
        view.M44 = 1f;

        var lens = camera->CameraBase.SceneCamera.RenderCamera;
        var projection = lens->ProjectionMatrix;
        var (near, far) = (lens->NearPlane, lens->FarPlane);
        projection.M33 = -((far + near) / (far - near));
        projection.M43 = -(far / (far - near) * near);

        return new CameraMatrices(view, projection);
    }
}
