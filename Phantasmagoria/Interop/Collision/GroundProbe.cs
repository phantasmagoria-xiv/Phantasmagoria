using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Interop.Collision;

// Asks the game's own collision for the ground under a point: floors, terrain, the house's real furniture and whatever
// the host has made solid. To be called on the framework thread.
internal sealed unsafe class GroundProbe(IPluginLog log)
{
    private const float StartsAbove = 1f;

    private bool faulted;

    // The height of the nearest ground straight down from a little above the point. Nothing when the ray meets none.
    public float? HeightUnder(Vector3 point)
    {
        try
        {
            var framework = Framework.Instance();
            var collision = framework == null ? null : framework->BGCollisionModule;
            if (collision == null || !IsFinite(point))
            {
                return null;
            }

            var from = point with { Y = point.Y + StartsAbove };
            return BGCollisionModule.RaycastMaterialFilter(from, -Vector3.UnitY, out var hit, StartsAbove + Arranging.FarthestDrop) && float.IsFinite(hit.Point.Y)
                ? hit.Point.Y
                : null;
        }
        catch (Exception failure)
        {
            if (!faulted)
            {
                log.Error(failure, "Could not ask the game for the ground under a point");
            }

            faulted = true;
            return null;
        }
    }

    // How far along a ray the first wall, floor or solid thing stands. Nothing when the ray meets none that near.
    public float? DistanceAlong(Vector3 from, Vector3 direction, float furthest)
    {
        try
        {
            var framework = Framework.Instance();
            if (framework == null || framework->BGCollisionModule == null || !IsFinite(from) || !IsFinite(direction))
            {
                return null;
            }

            return BGCollisionModule.RaycastMaterialFilter(from, direction, out var hit, furthest) && IsFinite(hit.Point)
                ? Vector3.Distance(from, hit.Point)
                : null;
        }
        catch (Exception failure)
        {
            if (!faulted)
            {
                log.Error(failure, "Could not ask the game what stands along a ray");
            }

            faulted = true;
            return null;
        }
    }

    private static bool IsFinite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
}
