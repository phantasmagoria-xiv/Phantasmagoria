using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Safety;

internal sealed class LiveStateController : IDisposable
{
    private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(0.5);

    private readonly IFramework framework;
    private readonly PlayContextReader playContext;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly EnvironmentDirector director;
    private readonly MasterFade fade = new(FadeDuration);
    private bool markedLive;

    public LiveStateController(
        IFramework framework,
        PlayContextReader playContext,
        PanicLatch panic,
        CrashMarker crashMarker,
        EnvironmentDirector director)
    {
        this.framework = framework;
        this.playContext = playContext;
        this.panic = panic;
        this.crashMarker = crashMarker;
        this.director = director;

        framework.Update += OnFrameworkUpdate;
    }

    public bool OverrideRequested { get; set; }

    public SuspendReasons SuspendReasons { get; private set; }

    public float Weight => fade.Weight;

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        fade.CutToBlack();
        director.Weight = 0f;
        RecordLiveness();
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        SuspendReasons = SuspendPolicy.Evaluate(
            playContext.Read(),
            panic.IsEngaged,
            crashMarker.PreviousSessionEndedWhileLive);

        if (panic.IsEngaged)
        {
            fade.CutToBlack();
        }
        else
        {
            fade.Advance(OverrideRequested && SuspendReasons == SuspendReasons.None, framework.UpdateDelta);
        }

        director.Weight = fade.Weight;
        RecordLiveness();
    }

    private void RecordLiveness()
    {
        var isLive = !fade.IsFullyOut;
        if (isLive == markedLive)
        {
            return;
        }

        markedLive = isLive;
        if (isLive)
        {
            crashMarker.MarkLive();
        }
        else
        {
            crashMarker.MarkIdle();
        }
    }
}
