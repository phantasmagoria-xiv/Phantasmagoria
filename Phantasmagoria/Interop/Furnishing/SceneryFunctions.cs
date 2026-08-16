using System.Numerics;
using System.Text;
using Phantasmagoria.Core.Furnishings;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Furnishing;

// A zone model made free-standing: drawn, lit and shadowed by the game. Its collision, when wanted, is SceneryCollider's.
internal static unsafe class SceneryFunctions
{
    public static BgObject* Create(string path, Placement placement, float presence)
    {
        BgObject* model;
        fixed (byte* named = Encoding.UTF8.GetBytes(path + "\0"))
        {
            model = BgObject.Create(named, (byte*)null);
        }

        if (model != null)
        {
            Place(model, placement, presence);
        }

        return model;
    }

    public static void Place(BgObject* model, Placement placement, float presence)
    {
        model->Position = placement.Position;
        model->Rotation = placement.Rotation;
        model->Scale = placement.Scale * MathF.Max(presence, 0.01f);
        model->NotifyTransformChanged();
    }

    public static void SetVisible(BgObject* model, bool visible) => model->IsVisible = visible;

    // The game sets 3 once the model and its textures are in. 2 while they are on their way.
    public static bool IsLoaded(BgObject* model) => model->LoadState >= 3;

    public static void Destroy(BgObject* model)
    {
        model->CleanupRender();
        model->Dtor(1);
    }
}
