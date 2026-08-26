using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using LayoutTransform = FFXIVClientStructs.FFXIV.Client.LayoutEngine.Transform;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed unsafe class SharedGroupFunctions
{
    private const short GlobalLayer = -1;
    private const uint AssignAKey = 0;
    private const byte CreateFlags = 1;
    private const int SharedGroupObjectType = 0xC;
    private const byte Undyed = 0;

    private readonly delegate* unmanaged<short, uint, LayoutTransform*, byte*, byte*, byte, uint, int, nint, nint, SharedGroupLayoutInstance*> create;
    private readonly delegate* unmanaged<SharedGroupLayoutInstance*, byte, void> setUpStains;
    private readonly delegate* unmanaged<SharedGroupLayoutInstance**, nint, void> destroy;

    public SharedGroupFunctions(ISigScanner scanner, CapabilityRegistry capabilities)
    {
        if (!scanner.TryScanText(Signatures.SharedGroupCreate, out var createAddress)
            || !scanner.TryScanText(Signatures.SharedGroupStainSetup, out var stainAddress)
            || !scanner.TryScanText(Signatures.SharedGroupDestroy, out var destroyAddress))
        {
            capabilities.Report(CapabilityId.Furnishing, CapabilityState.SignatureMissing);
            return;
        }

        create = (delegate* unmanaged<short, uint, LayoutTransform*, byte*, byte*, byte, uint, int, nint, nint, SharedGroupLayoutInstance*>)createAddress;
        setUpStains = (delegate* unmanaged<SharedGroupLayoutInstance*, byte, void>)stainAddress;
        destroy = (delegate* unmanaged<SharedGroupLayoutInstance**, nint, void>)destroyAddress;
        capabilities.Report(CapabilityId.Furnishing, CapabilityState.AwaitingSelfTest);
    }

    public SharedGroupLayoutInstance* Create(string sharedGroupPath, LayoutTransform transform)
    {
        if (create == null)
        {
            return null;
        }

        var path = new byte[Encoding.UTF8.GetByteCount(sharedGroupPath) + 1];
        Encoding.UTF8.GetBytes(sharedGroupPath, path);

        SharedGroupLayoutInstance* instance;
        fixed (byte* pathBytes = path)
        {
            instance = create(GlobalLayer, AssignAKey, &transform, pathBytes, null, CreateFlags, 0, SharedGroupObjectType, 0, 0);
        }

        if (instance == null)
        {
            return null;
        }

        setUpStains(instance, Undyed);
        instance->SetTransformImpl(&transform);
        return instance;
    }

    public void Destroy(SharedGroupLayoutInstance* instance)
    {
        if (instance == null || destroy == null)
        {
            return;
        }

        instance->Deinit();
        var held = instance;
        destroy(&held, 0);
    }

    public static bool Play(SharedGroupLayoutInstance* instance, int state, uint heldForMs) =>
        instance != null
        && state is >= 0 and < SharedGroupFile.Places
        && instance->IsTimelineIndexValid((uint)state)
        && instance->PlayTimeline((uint)state, heldForMs);

    public static bool Lists(SharedGroupLayoutInstance* instance, FurnishingStates states)
    {
        var listed = instance->TimelineIndices;
        for (var slot = 0; slot < listed.Length; slot++)
        {
            var expected = states.All.FirstOrDefault(state => state.Index == slot).Timeline;
            if (listed[slot] != expected)
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsLoaded(SharedGroupLayoutInstance* instance) => instance != null && instance->IsPrimaryLoaded();

    public static bool CanDye =>
        SharedGroupLayoutInstance.MemberFunctionPointers.ReapplyStain != null && SharedGroupLayoutInstance.MemberFunctionPointers.GetObjectStainColorByIndex != null;

    // Zero gives the item back its own colour. The game says no to an item it cannot dye.
    public static bool Dye(SharedGroupLayoutInstance* instance, int dye) =>
        instance != null
        && CanDye
        && dye is >= 0 and < SharedGroupLayoutInstance.ObjectStainCount
        && instance->StainInfo != null
        && instance->TryApplyStain((byte)dye);
}
