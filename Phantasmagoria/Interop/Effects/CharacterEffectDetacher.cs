using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Interop.Effects;

internal sealed unsafe class CharacterEffectDetacher : IDisposable
{
    private delegate nint LoadEffectResource(void* job, nint unknown, byte* filePath, byte* fileData, uint dataSize, ResourceHandle* handle, uint unknown2);

    private readonly CapabilityRegistry capabilities;
    private readonly IPluginLog log;
    private readonly Hook<LoadEffectResource>? hook;
    private readonly HashSet<string> tracked = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> endFrames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock gate = new();
    private volatile int trackedCount;
    private int effectsDetached;

    public CharacterEffectDetacher(ISigScanner scanner, IGameInteropProvider interop, CapabilityRegistry capabilities, IPluginLog log)
    {
        this.capabilities = capabilities;
        this.log = log;
        if (!scanner.TryScanText(Signatures.EffectResourceLoad, out var address))
        {
            capabilities.Report(CapabilityId.FreeStandingCharacterEffect, CapabilityState.SignatureMissing);
            return;
        }

        hook = interop.HookFromAddress<LoadEffectResource>(address, Detour);
        hook.Enable();
        capabilities.Report(CapabilityId.FreeStandingCharacterEffect, CapabilityState.AwaitingSelfTest);
    }

    public int EffectsDetached => Volatile.Read(ref effectsDetached);

    public void Track(string path)
    {
        lock (gate)
        {
            if (tracked.Add(path))
            {
                trackedCount = tracked.Count;
            }
        }
    }

    public int? EndFrameOf(string path) => endFrames.TryGetValue(path, out var frame) ? frame : null;

    public void ForgetAll()
    {
        lock (gate)
        {
            tracked.Clear();
            trackedCount = 0;
        }
    }

    public void Dispose() => hook?.Dispose();

    private nint Detour(void* job, nint unknown, byte* filePath, byte* fileData, uint dataSize, ResourceHandle* handle, uint unknown2)
    {
        if (trackedCount > 0 && filePath != null && fileData != null && dataSize > 0)
        {
            try
            {
                Alter(filePath, new Span<byte>(fileData, (int)Math.Min(dataSize, int.MaxValue)));
            }
            catch (Exception exception)
            {
                log.Error(exception, "Could not detach a character effect as it loaded");
                capabilities.Report(CapabilityId.FreeStandingCharacterEffect, CapabilityState.Faulted, exception.Message);
            }
        }

        return hook!.Original(job, unknown, filePath, fileData, dataSize, handle, unknown2);
    }

    private void Alter(byte* filePath, Span<byte> file)
    {
        var path = WithoutRedirectionTag(Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(filePath)));
        lock (gate)
        {
            if (!tracked.Contains(path))
            {
                return;
            }
        }

        if (AvfxTimeline.EndFrame(file) is { } frame)
        {
            endFrames[path] = frame;
        }

        if (AvfxTimeline.DetachFromCharacter(file) > 0)
        {
            Interlocked.Increment(ref effectsDetached);
            capabilities.ConfirmSelfTest(CapabilityId.FreeStandingCharacterEffect);
        }
    }

    // Mod loaders such as Penumbra prefix the paths they redirect with a tag between bars, as in "|1_2_20EF|vfx/...".
    private static string WithoutRedirectionTag(string path) =>
        path.StartsWith('|') && path.IndexOf('|', 1) is > 0 and var close ? path[(close + 1)..] : path;
}
