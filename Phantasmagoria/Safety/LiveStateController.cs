using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Housing;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Safety;

internal sealed class LiveStateController : IDisposable
{
    private const SuspendReasons ReasonsThatDestroyObjects =
        SuspendReasons.NotLoggedIn | SuspendReasons.ChangingZone | SuspendReasons.Panic | SuspendReasons.CrashRecovery;

    private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan UnloadTeardownTimeout = TimeSpan.FromSeconds(2);

    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly PlayContextReader playContext;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly EnvironmentDirector director;
    private readonly IReadOnlyList<ISceneStage> stages;
    private readonly StageLocator locator;
    private readonly IObjectTable objects;
    private readonly MasterFade fade = new(FadeDuration);
    private bool markedLive;

    public LiveStateController(
        IFramework framework,
        IClientState clientState,
        PlayContextReader playContext,
        PanicLatch panic,
        CrashMarker crashMarker,
        EnvironmentDirector director,
        IReadOnlyList<ISceneStage> stages,
        StageLocator locator,
        IObjectTable objects)
    {
        this.framework = framework;
        this.clientState = clientState;
        this.playContext = playContext;
        this.panic = panic;
        this.crashMarker = crashMarker;
        this.director = director;
        this.stages = stages;
        this.locator = locator;
        this.objects = objects;

        framework.Update += OnFrameworkUpdate;
        clientState.TerritoryChanged += OnTerritoryChanged;
        clientState.Logout += OnLogout;
    }

    public bool OverrideRequested { get; set; }

    public SuspendReasons SuspendReasons { get; private set; }

    public float Weight => fade.Weight;

    public int ZoneChangesSeen { get; private set; }

    public StageLocation Location { get; private set; } = StageLocation.Nowhere;

    public YardAnchor? YardAnchor { get; set; }

    public float YardWeight { get; private set; } = 1f;

    public IReadOnlyList<int> LiveObjectCounts => [.. stages.Select(stage => stage.LiveCount)];

    private bool AnyObjectsLive => stages.Any(stage => stage.LiveCount > 0);

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Logout -= OnLogout;

        fade.CutToBlack();
        director.Weight = 0f;
        DestroyObjectsOnFrameworkThread("plugin unloading");
        RecordLiveness();
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        FrameClock.Timings.EndFrame(DateTimeOffset.Now, Location.Kind.ToString());
        using (FrameClock.Measure("Safety checks"))
        {
            SuspendReasons = SuspendPolicy.Evaluate(
                playContext.Read(),
                panic.IsEngaged,
                crashMarker.PreviousSessionEndedWhileLive);

            Location = locator.Locate();
            YardWeight = MeasureYardWeight();
        }

        TendObjects();
        using var fading = FrameClock.Measure("Environment fade");
        AdvanceEnvironmentFade();
        RecordLiveness();
    }

    private void TendObjects()
    {
        var destroying = SuspendReasons & ReasonsThatDestroyObjects;
        if (destroying != SuspendReasons.None)
        {
            if (AnyObjectsLive)
            {
                DestroyObjects($"suspend: {destroying}");
            }

            return;
        }

        foreach (var stage in stages)
        {
            stage.SetVisible(SuspendReasons == SuspendReasons.None);
            using var tending = FrameClock.Measure(stage.Name);
            stage.Tend(framework.UpdateDelta);
        }
    }

    private void AdvanceEnvironmentFade()
    {
        if (panic.IsEngaged)
        {
            fade.CutToBlack();
        }
        else
        {
            fade.Advance(OverrideRequested && SuspendReasons == SuspendReasons.None, framework.UpdateDelta);
        }

        director.Weight = fade.Weight * YardWeight;
    }

    private float MeasureYardWeight()
    {
        if (YardAnchor is null)
        {
            return 1f;
        }

        return objects.LocalPlayer is { } player ? YardAnchor.WeightFor(Location, player.Position) : 0f;
    }

    private void OnTerritoryChanged(uint territory)
    {
        ZoneChangesSeen++;
        DestroyObjects($"territory changed to {territory}");
    }

    private void OnLogout(int type, int code) => DestroyObjects("logout");

    public void DestroyStagedObjects(string cause) => DestroyObjects(cause);

    private void DestroyObjects(string cause)
    {
        foreach (var stage in stages)
        {
            stage.DestroyAll(cause);
        }
    }

    private void DestroyObjectsOnFrameworkThread(string cause)
    {
        if (framework.IsFrameworkUnloading)
        {
            return;
        }

        if (framework.IsInFrameworkUpdateThread)
        {
            DestroyObjects(cause);
        }
        else
        {
            framework.RunOnFrameworkThread(() => DestroyObjects(cause)).Wait(UnloadTeardownTimeout);
        }
    }

    private void RecordLiveness()
    {
        var isLive = !fade.IsFullyOut || AnyObjectsLive;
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
