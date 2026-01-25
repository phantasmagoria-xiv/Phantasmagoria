using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Safety;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Interop.Staging;

internal sealed class SceneRealiser : IDisposable
{
    private const SuspendReasons ReasonsObjectsCannotExist =
        SuspendReasons.NotLoggedIn | SuspendReasons.ChangingZone | SuspendReasons.Panic | SuspendReasons.CrashRecovery;

    private static readonly TimeSpan SettleAfterArrival = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan QuietBeforeSaving = TimeSpan.FromSeconds(2);

    private readonly IFramework framework;
    private readonly IObjectTable objects;
    private readonly LiveStateController liveState;
    private readonly EnvironmentDirector director;
    private readonly RemoteDirection remote;
    private readonly TableauStore store;
    private readonly FurnishingStage furnishings;
    private readonly LightStage lights;
    private readonly EffectStage effects;
    private readonly StageFollower follower = new();
    private TimeSpan settling = SettleAfterArrival;
    private TimeSpan sinceLastEdit;
    private int savedRevision;
    private int seenRevision;

    public SceneRealiser(
        IFramework framework,
        IObjectTable objects,
        LiveStateController liveState,
        EnvironmentDirector director,
        RemoteDirection remote,
        TableauStore store,
        SceneEditor editor,
        FurnishingStage furnishings,
        LightStage lights,
        EffectStage effects)
    {
        this.framework = framework;
        this.objects = objects;
        this.liveState = liveState;
        this.director = director;
        this.remote = remote;
        this.store = store;
        this.furnishings = furnishings;
        this.lights = lights;
        this.effects = effects;
        Editor = editor;

        framework.Update += OnFrameworkUpdate;
    }

    public SceneEditor Editor { get; }

    public Func<Scene, Scene> Admit { get; set; } = scene => scene;

    public Scene Shown => Admit(Editor.Current);

    public ActiveStage? Stage => follower.Active;

    public bool IsOnThePremises => follower.Active is { } active && StageKey.For(liveState.Location) == active.Key;

    // A yard's dressing is realised only within its reach, or on its plot when it has none; rooms are always in sight.
    private bool IsWithinSightOfTheStage =>
        follower.Active is not { Location.Kind: StageKind.Yard }
        || IsOnThePremises
        || (liveState.YardAnchor is not null && liveState.YardWeight > 0f);

    public bool HasUnsavedChanges => Editor.Revision != savedRevision;

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        SaveIfChanged();
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        FollowTheStage();
        DirectTheEnvironment();
        RealiseObjectsWhenSafe();
        SaveOnceEditingPauses();
    }

    private void FollowTheStage()
    {
        var leaving = follower.Active;
        if (!follower.Follow(liveState.Location))
        {
            return;
        }

        if (leaving is { } left)
        {
            SaveIfChanged(left.Key);
        }

        Editor.Open(follower.Active is { } arrived ? store.Load(arrived.Key) : Scene.Empty);
        savedRevision = seenRevision = Editor.Revision;
        settling = SettleAfterArrival;
    }

    private void DirectTheEnvironment()
    {
        liveState.YardAnchor = follower.Active is { Location.Kind: StageKind.Yard } yard && Editor.Current.Reach is { } reach
            ? new YardAnchor(yard.Location, reach)
            : null;

        if (remote.Held is not null)
        {
            return;
        }

        // The last look is kept while it fades out, so leaving a show never snaps back to the real sky.
        var environment = Shown.Environment;
        if (!environment.IsEmpty || liveState.Weight <= 0f)
        {
            director.Target = environment;
        }

        liveState.OverrideRequested = !environment.IsEmpty;
    }

    private void RealiseObjectsWhenSafe()
    {
        var unsafeNow = (liveState.SuspendReasons & ReasonsObjectsCannotExist) != SuspendReasons.None
            || objects.LocalPlayer is null;
        if (unsafeNow)
        {
            settling = SettleAfterArrival;
            return;
        }

        if (settling > TimeSpan.Zero)
        {
            settling -= framework.UpdateDelta;
            return;
        }

        var scene = IsWithinSightOfTheStage ? Shown : Scene.Empty;
        furnishings.Reconcile(scene.Furnishings);
        lights.Reconcile(scene.Lights);
        effects.Reconcile(scene.Effects);
    }

    private void SaveOnceEditingPauses()
    {
        if (Editor.Revision != seenRevision)
        {
            seenRevision = Editor.Revision;
            sinceLastEdit = TimeSpan.Zero;
            return;
        }

        sinceLastEdit += framework.UpdateDelta;
        if (sinceLastEdit >= QuietBeforeSaving)
        {
            SaveIfChanged();
        }
    }

    private void SaveIfChanged() => SaveIfChanged(follower.Active?.Key);

    private void SaveIfChanged(string? stageKey)
    {
        if (stageKey is null || !HasUnsavedChanges)
        {
            return;
        }

        store.Save(stageKey, Editor.Current);
        savedRevision = Editor.Revision;
    }
}
