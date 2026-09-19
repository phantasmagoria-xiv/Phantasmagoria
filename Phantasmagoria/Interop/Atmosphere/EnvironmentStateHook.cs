using System.Diagnostics;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed unsafe class EnvironmentStateHook : IDisposable
{
    private const CapabilityId Capability = CapabilityId.EnvironmentOverride;
    private const CapabilityId Grading = CapabilityId.ColourGrade;
    private const int RenderedStateOffset = 0x58;

    private delegate nint CopyEnvironmentState(EnvState* destination, EnvState* source);

    private readonly CapabilityRegistry capabilities;
    private readonly EnvironmentDirector director;
    private readonly IPluginLog log;
    private readonly Hook<CopyEnvironmentState>? hook;
    private readonly bool grades;
    private readonly GradeGuard gradeGuard = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private TimeSpan lastFrame;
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
            capabilities.Report(Grading, CapabilityState.SignatureMissing, "Needs the environment override");
            return;
        }

        grades = ColourGrade.LayoutIsKnown;
        capabilities.Report(Grading, grades ? CapabilityState.AwaitingSelfTest : CapabilityState.SignatureMissing, grades ? null : "The colour filter's layout has changed");
        hook = interop.HookFromAddress<CopyEnvironmentState>(address, DirectAfterGameCopy);
        hook.Enable();
        capabilities.Report(Capability, CapabilityState.AwaitingSelfTest);
    }

    public EnvironmentProbe Probe { get; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    // What the grade guard last let through, for debugging.
    public GradeLook? GradeShown => gradeGuard.Shown;

    public void Dispose()
    {
        hook?.Dispose();
    }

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
            var real = EnvStateSampling.Sample(in layout) with { Grade = grades ? ColourGrade.Sample(in destination->ColorFilter) : GradeLook.Neutral };
            var directed = director.Direct(real);
            if (directed != real)
            {
                EnvStateSampling.Apply(ref layout, directed);
            }

            if (grades)
            {
                Grade(destination, real.Grade, directed.Grade);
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

    // A grade the game would show by itself is left alone. Anything else passes the grade guard on its way in and out.
    private void Grade(EnvState* destination, GradeLook real, GradeLook directed)
    {
        var now = clock.Elapsed;
        var elapsed = now - lastFrame;
        lastFrame = now;
        if (directed == real && gradeGuard.IsSettledOn(real))
        {
            gradeGuard.Rest(real, elapsed);
            return;
        }

        var shown = gradeGuard.Admit(directed, elapsed, FlashingGranted());
        if (shown != real)
        {
            ColourGrade.Apply(ref destination->ColorFilter, shown);
            capabilities.ConfirmSelfTest(Grading);
        }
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
