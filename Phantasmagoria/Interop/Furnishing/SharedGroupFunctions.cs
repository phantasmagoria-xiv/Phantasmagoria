// Call shapes ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio).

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
    private const uint GenerateKey = 0;
    private const byte CreateFlags = 1;
    private const int SharedGroupObjectType = 0xC;
    private const byte DefaultStain = 0;
    private const int IsLoadedVirtualSlot = 22;

    private readonly delegate* unmanaged<short, uint, LayoutTransform*, byte*, byte*, byte, uint, int, nint, nint, SharedGroupLayoutInstance*> create;
    private readonly delegate* unmanaged<SharedGroupLayoutInstance**, nint, void> destroy;
    private readonly delegate* unmanaged<SharedGroupLayoutInstance*, byte, void> setupStains;

    public SharedGroupFunctions(ISigScanner scanner, CapabilityRegistry capabilities)
    {
        var resolved =
            scanner.TryScanText(Signatures.SharedGroupCreate, out var createAddress)
            & scanner.TryScanText(Signatures.SharedGroupDestroy, out var destroyAddress)
            & scanner.TryScanText(Signatures.SharedGroupStainSetup, out var stainAddress);

        if (!resolved)
        {
            capabilities.Report(CapabilityId.Furnishing, CapabilityState.SignatureMissing);
            return;
        }

        create = (delegate* unmanaged<short, uint, LayoutTransform*, byte*, byte*, byte, uint, int, nint, nint, SharedGroupLayoutInstance*>)createAddress;
        destroy = (delegate* unmanaged<SharedGroupLayoutInstance**, nint, void>)destroyAddress;
        setupStains = (delegate* unmanaged<SharedGroupLayoutInstance*, byte, void>)stainAddress;
        capabilities.Report(CapabilityId.Furnishing, CapabilityState.AwaitingSelfTest);
    }

    public SharedGroupLayoutInstance* Create(string sharedGroupPath, LayoutTransform transform)
    {
        fixed (byte* path = Encoding.UTF8.GetBytes(sharedGroupPath + '\0'))
        {
            var instance = create(GlobalLayer, GenerateKey, &transform, path, null, CreateFlags, 0, SharedGroupObjectType, 0, 0);
            if (instance != null)
            {
                setupStains(instance, DefaultStain);
                instance->SetTransformImpl(&transform);
            }

            return instance;
        }
    }

    public void Destroy(SharedGroupLayoutInstance* instance)
    {
        instance->Deinit();
        destroy(&instance, 0);
    }

    // Plays the animation the furnishing keeps for a state, starting as far into it as the state has already been held.
    public static bool Play(SharedGroupLayoutInstance* instance, int state, uint heldForMs) =>
        instance != null && state is >= 0 and < SharedGroupFile.Places && instance->IsTimelineIndexValid((uint)state) && instance->PlayTimeline((uint)state, heldForMs);

    // Whether the furnishing, once loaded, lists the same animation for each state as its file was read to.
    public static bool Lists(SharedGroupLayoutInstance* instance, FurnishingStates states)
    {
        var listed = instance->TimelineIndices;
        for (var place = 0; place < listed.Length; place++)
        {
            var read = states.All.FirstOrDefault(state => state.Index == place).Timeline;
            if (listed[place] != read)
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsLoaded(SharedGroupLayoutInstance* instance)
    {
        var virtualTable = *(nint**)instance;
        var isLoaded = (delegate* unmanaged<SharedGroupLayoutInstance*, byte>)virtualTable[IsLoadedVirtualSlot];
        return isLoaded(instance) != 0;
    }
}
