using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed unsafe class EnvironmentStateHook : IDisposable
{
    private const CapabilityId Capability = CapabilityId.EnvironmentOverride;
    private const int RenderedStateOffset = 0x58;

    private delegate nint CopyEnvironmentState(EnvState* destination, EnvState* source);

    private readonly CapabilityRegistry capabilities;
    private readonly EnvironmentDirector director;
    private readonly IPluginLog log;
    private readonly Hook<CopyEnvironmentState>? hook;
    private bool selfTestPassed;
    private bool faulted;

    public EnvironmentStateHook(
        ISigScanner scanner,
        IGameInteropProvider interop,
        CapabilityRegistry capabilities,
        EnvironmentDirector director,
        IPluginLog log)
    {
        this.capabilities = capabilities;
        this.director = director;
        this.log = log;

        if (!scanner.TryScanText(Signatures.EnvironmentStateCopy, out var address))
        {
            capabilities.Report(Capability, CapabilityState.SignatureMissing);
            return;
        }

        hook = interop.HookFromAddress<CopyEnvironmentState>(address, DirectAfterGameCopy);
        hook.Enable();
        capabilities.Report(Capability, CapabilityState.AwaitingSelfTest);
    }

    public EnvironmentProbe Probe { get; } = new();

    public void Dispose() => hook?.Dispose();

    private nint DirectAfterGameCopy(EnvState* destination, EnvState* source)
    {
        var result = hook!.Original(destination, source);
        Probe.CountRoute(destination, source);
        if (faulted || !IsTheStateTheGameRenders(destination))
        {
            return result;
        }

        try
        {
            Probe.ObserveReal(destination);
            ref var layout = ref *(EnvironmentLayout*)destination;
            var real = EnvStateSampling.Sample(in layout);
            var directed = director.Direct(real);
            if (directed != real)
            {
                EnvStateSampling.Apply(ref layout, directed);
            }

            Probe.PokeAndObserveDirected(destination);

            ConfirmSelfTestOnce();
        }
        catch (Exception failure)
        {
            faulted = true;
            capabilities.Report(Capability, CapabilityState.Faulted, failure.Message);
            log.Error(failure, "Environment override disabled after a failure inside the hook");
        }

        return result;
    }

    private static bool IsTheStateTheGameRenders(EnvState* destination)
    {
        var manager = (nint)EnvManager.Instance();
        return manager != 0 && (nint)destination == manager + RenderedStateOffset;
    }

    private void ConfirmSelfTestOnce()
    {
        if (selfTestPassed)
        {
            return;
        }

        selfTestPassed = true;
        capabilities.ConfirmSelfTest(Capability);
    }
}
