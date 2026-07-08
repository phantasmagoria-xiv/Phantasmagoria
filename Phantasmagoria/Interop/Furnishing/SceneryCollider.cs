using System.Numerics;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Furnishing;

// A collider of our own in the zone's collision scene: the game's collision mesh for a model where the zone gives it one,
// otherwise a box around the model's bounds. Walls and floors made this way stop the character as the game's own do.
internal static unsafe class SceneryCollider
{
    private const ulong ZoneLayer = 1;

    public readonly record struct Made(nint Scene, nint Collider, Vector3 BoxCentre, Vector3 BoxSize);

    public static Made? Add(string? mesh, Vector3 boundsMin, Vector3 boundsMax, Placement placement, float presence)
    {
        var scene = ZoneScene();
        if (scene == null)
        {
            return null;
        }

        var (translation, rotation, scale) = (placement.Position, EulerOf(placement.Rotation), placement.Scale);
        Collider* collider;
        Vector3 centre = default, size = default;
        if (mesh is not null)
        {
            fixed (byte* path = Encoding.UTF8.GetBytes(mesh + "\0"))
            {
                collider = (Collider*)scene->AddColliderMesh(ZoneLayer, path, true, &translation, &rotation, &scale);
            }
        }
        else
        {
            (centre, size) = ((boundsMin + boundsMax) / 2, Vector3.Max(boundsMax - boundsMin, new Vector3(0.05f)));
            collider = (Collider*)scene->AddColliderBox(ZoneLayer, &translation, &rotation, &scale);
        }

        if (collider == null)
        {
            return null;
        }

        var made = new Made((nint)scene, (nint)collider, centre, size);
        Place(made, placement, presence);
        return made;
    }

    public static void Place(Made made, Placement placement, float presence)
    {
        if (!StillThere(made))
        {
            return;
        }

        var collider = (Collider*)made.Collider;
        var scale = placement.Scale * MathF.Max(presence, 0.01f);
        var rotation = EulerOf(placement.Rotation);
        var translation = placement.Position;
        if (made.BoxSize != default)
        {
            translation += Vector3.Transform(made.BoxCentre * scale, placement.Rotation);
            scale *= made.BoxSize / 2;
        }

        collider->SetTranslation(&translation);
        collider->SetRotation(&rotation);
        collider->SetScale(&scale);
    }

    public static void Remove(Made made)
    {
        if (StillThere(made))
        {
            ((SceneWrapper*)made.Scene)->RemoveCollider((Collider*)made.Collider);
        }
    }

    // The zone's scene goes when the zone does. A collider is only touched while its scene still holds it.
    public static bool StillThere(Made made)
    {
        var scene = ZoneScene();
        if (scene == null || (nint)scene != made.Scene)
        {
            return false;
        }

        foreach (var collider in scene->Scene->Colliders)
        {
            if ((nint)collider == made.Collider)
            {
                return true;
            }
        }

        return false;
    }

    private static SceneWrapper* ZoneScene()
    {
        var framework = Framework.Instance();
        var module = framework == null ? null : framework->BGCollisionModule;
        return module == null || module->SceneManager == null || module->SceneManager->NumScenes == 0 ? null : module->SceneManager->FirstScene;
    }

    // The game turns a collider by angles about X, then Y, then Z.
    public static Vector3 EulerOf(Quaternion rotation)
    {
        var m = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(rotation));
        var y = MathF.Asin(Math.Clamp(-m.M13, -1f, 1f));
        return MathF.Abs(m.M13) < 0.9999f
            ? new Vector3(MathF.Atan2(m.M23, m.M33), y, MathF.Atan2(m.M12, m.M11))
            : new Vector3(MathF.Atan2(-m.M32, m.M22), y, 0f);
    }
}
