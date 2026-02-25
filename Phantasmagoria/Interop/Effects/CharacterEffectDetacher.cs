// Hook shape ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio).

using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Interop.Effects;

internal sealed unsafe class CharacterEffectDetacher : IDisposable
{
    private const CapabilityId Capability = CapabilityId.FreeStandingCharacterEffect;

    private delegate nint LoadEffectResource(
        void* job, nint unknown1, byte* filePath, byte* fileData, uint dataSize, ResourceHandle* handle, uint unknown2);

    private readonly CapabilityRegistry capabilities;
    private readonly IPluginLog log;
    private readonly Hook<LoadEffectResource>? hook;
    private readonly Lock gate = new();
    private readonly HashSet<string> trackedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> endFrames = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool anyTracked;

    public CharacterEffectDetacher(
        ISigScanner scanner,
        IGameInteropProvider interop,
        CapabilityRegistry capabilities,
        IPluginLog log)
    {
        this.capabilities = capabilities;
        this.log = log;

        if (!scanner.TryScanText(Signatures.EffectResourceLoad, out var address))
        {
            capabilities.Report(Capability, CapabilityState.SignatureMissing);
            return;
        }

        hook = interop.HookFromAddress<LoadEffectResource>(address, DetachTrackedEffectsOnLoad);
        hook.Enable();
        capabilities.Report(Capability, CapabilityState.AwaitingSelfTest);
    }

    public int EffectsDetached { get; private set; }

    public void Track(string path)
    {
        lock (gate)
        {
            trackedPaths.Add(path);
            anyTracked = true;
        }
    }

    // The frame an effect's timeline ends on, once the game has loaded its file while it was tracked.
    public int? EndFrameOf(string path)
    {
        lock (gate)
        {
            return endFrames.TryGetValue(path, out var frame) ? frame : null;
        }
    }

    public void ForgetAll()
    {
        lock (gate)
        {
            trackedPaths.Clear();
            anyTracked = false;
        }
    }

    public void Dispose() => hook?.Dispose();

    private nint DetachTrackedEffectsOnLoad(
        void* job, nint unknown1, byte* filePath, byte* fileData, uint dataSize, ResourceHandle* handle, uint unknown2)
    {
        if (anyTracked && filePath != null && fileData != null)
        {
            try
            {
                DetachIfTracked(filePath, new Span<byte>(fileData, checked((int)dataSize)));
            }
            catch (Exception failure)
            {
                capabilities.Report(Capability, CapabilityState.Faulted, failure.Message);
                log.Error(failure, "Could not detach an effect from its character binding");
            }
        }

        return hook!.Original(job, unknown1, filePath, fileData, dataSize, handle, unknown2);
    }

    private void DetachIfTracked(byte* filePath, Span<byte> file)
    {
        var path = Marshal.PtrToStringUTF8((nint)filePath);
        lock (gate)
        {
            if (path is null || !trackedPaths.Contains(path))
            {
                return;
            }
        }

        if (AvfxTimeline.EndFrame(file) is { } endFrame)
        {
            lock (gate)
            {
                endFrames[path] = endFrame;
            }
        }

        if (AvfxTimeline.DetachFromCharacter(file) > 0)
        {
            EffectsDetached++;
            capabilities.ConfirmSelfTest(Capability);
        }
    }
}
