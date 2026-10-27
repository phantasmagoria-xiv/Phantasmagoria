using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Loading;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Assets;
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
    private static readonly TimeSpan ObjectFade = TimeSpan.FromSeconds(0.7);

    private readonly IFramework framework;
    private readonly IObjectTable objects;
    private readonly LiveStateController liveState;
    private readonly EnvironmentDirector director;
    private readonly RemoteDirection remote;
    private readonly TableauStore store;
    private readonly FurnishingStage furnishings;
    private readonly SceneryStage scenery;
    private readonly PosterStage posters;
    private readonly ModelStage models;
    private readonly LightStage lights;
    private readonly EffectStage effects;
    private readonly StageFollower follower = new();
    private readonly EffectGuard effectGuard = new();
    private TimeSpan settling = SettleAfterArrival;
    private TimeSpan sinceLastEdit;
    private int savedRevision;
    private int seenRevision;
    private Scene dressing = Scene.Empty;
    private float objectPresence;
    private bool isOnLoan;
    private ZoneLayers zones = ZoneLayers.None;
    private (string Key, Task<Scene> Load)? opening;
    private readonly Trickle<SceneFurnishing> furnishingsComing = new();
    private readonly Trickle<SceneLight> lightsComing = new();
    private readonly Trickle<SceneEffect> effectsComing = new();

    public SceneRealiser(
        IFramework framework,
        IObjectTable objects,
        LiveStateController liveState,
        EnvironmentDirector director,
        RemoteDirection remote,
        TableauStore store,
        SceneEditor editor,
        FurnishingStage furnishings,
        SceneryStage scenery,
        PosterStage posters,
        ModelStage models,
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
        this.scenery = scenery;
        this.posters = posters;
        this.models = models;
        this.lights = lights;
        this.effects = effects;
        Editor = editor;

        framework.Update += OnFrameworkUpdate;
    }

    public SceneEditor Editor { get; }

    public Func<Scene, Scene> Admit { get; set; } = scene => scene;

    // Lays what is being performed over the admitted tableau. The editor's copy is never touched by it.
    public Func<Scene, Scene> Perform { get; set; } = scene => scene;

    // The environment part of what is being performed and the moment it is at, which the director lays over
    // the zones this player stands in.
    public Func<(IPerformedLook? Look, long AtMs)> Performed { get; set; } = () => (null, 0);

    public ShowingLimiter Limiter { get; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public Func<FlashLimit> FlashLimitChosen { get; set; } = () => default;

    public Func<int> ObjectsPerFrame { get; set; } = () => LoadingChoices.DefaultObjectsPerFrame;

    // True while a scene is still being let into the world a few objects at a time.
    public bool IsArriving => furnishingsComing.IsFlowing || lightsComing.IsFlowing || effectsComing.IsFlowing;

    public Scene Shown
    {
        get
        {
            var admitted = Admitted(Editor.Current);
            return Limiter.Limit(admitted, Perform(admitted), objects.LocalPlayer?.Position, isOnLoan);
        }
    }

    public ActiveStage? Stage => follower.Active;

    // Shown on this client alone and never kept: what a click would place, while it is on the pointer.
    public IReadOnlyList<SceneFurnishing> Preview { get; set; } = [];

    // The yard's own land. Rooms have none: indoors a scene may go anywhere.
    public int SceneryLoading => scenery.Loading;

    public PlotLand? Land => follower.Active is { Location.Kind: StageKind.Yard } yard ? PlotLand.Of(yard.Location) : null;

    public bool IsOnThePremises => follower.Active is { } active && StageKey.For(liveState.Location) == active.Key;

    // A yard's dressing is realised only near its land. Rooms are always in sight.
    private bool IsWithinSightOfTheStage =>
        follower.Active is not { Location.Kind: StageKind.Yard }
        || IsOnThePremises
        || (liveState.YardAnchor is not null && liveState.YardWeight > 0f);

    public bool HasUnsavedChanges => !isOnLoan && opening is null && Editor.Revision != savedRevision;

    public bool IsOpening => opening is not null;

    // A venue's scene, or nothing in its place, held for someone who may not edit it: shown, and never saved as the player's own scene.
    public void Borrow(Scene scene)
    {
        opening = null;
        Editor.Open(scene);
        isOnLoan = true;
    }

    public void KeepAsThePlayersOwn() => (isOnLoan, opening) = (false, null);

    // The stored scene is read away from the frame. The stage stays empty, and nothing is saved over it, until it is in.
    public void ReopenThePlayersOwn()
    {
        isOnLoan = false;
        Editor.Open(Scene.Empty);
        savedRevision = seenRevision = Editor.Revision;
        opening = follower.Active is { Key: var key } ? (key, Task.Run(() => store.Load(key))) : null;
    }

    private void FinishOpening()
    {
        if (opening is not { Load.IsCompleted: true } done)
        {
            return;
        }

        var (key, load) = done;
        opening = null;
        if (follower.Active?.Key == key && !isOnLoan && load.IsCompletedSuccessfully)
        {
            Editor.Open(load.Result);
            savedRevision = seenRevision = Editor.Revision;
        }
    }

    public void ForgetWhatIsStoredHere()
    {
        opening = null;
        if (follower.Active is { } stage)
        {
            store.Save(stage.Key, Scene.Empty);
        }
    }

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        SaveIfChanged();
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        using (FrameClock.Measure("Opening scenes"))
        {
            FollowTheStage();
            FinishOpening();
        }

        using (FrameClock.Measure("Environment"))
        {
            DirectTheEnvironment();
        }

        RealiseObjectsWhenSafe();
        using var saving = FrameClock.Measure("Saving scenes");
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

        ReopenThePlayersOwn();
        Settle();
    }

    private void Settle()
    {
        settling = SettleAfterArrival;
        furnishingsComing.Restart();
        lightsComing.Restart();
        effectsComing.Restart();
    }

    private void DirectTheEnvironment()
    {
        liveState.YardAnchor = follower.Active is { Location.Kind: StageKind.Yard } yard ? new YardAnchor(yard.Location, Land) : null;

        if (remote.Held is not null)
        {
            director.Zones = zones = ZoneLayers.None;
            director.Perform(null, 0);
            return;
        }

        var admitted = Admitted(Editor.Current);
        var shown = Perform(admitted);
        var shownZones = Land is { } land ? land.KeptTo(shown.Zones) : shown.Zones;
        if (!zones.AreOf(shownZones))
        {
            zones = new ZoneLayers(shownZones, zones);
        }

        // The last look is kept while it fades out, so leaving a show never snaps back to the real sky.
        var isWanted = !shown.Environment.IsEmpty || !zones.IsEmpty;
        if (isWanted || liveState.Weight <= 0f)
        {
            var (performed, atMs) = Performed();
            director.Target = admitted.Environment;
            director.Zones = zones;
            director.Perform(performed, atMs);
        }

        director.StandAt(objects.LocalPlayer?.Position);
        liveState.OverrideRequested = isWanted;
    }

    // Everyone sees a yard kept to its land, whatever its tableau holds.
    private Scene Admitted(Scene scene) => Admit(Land is { } land ? land.KeptTo(scene) : scene);

    private void RealiseObjectsWhenSafe()
    {
        var unsafeNow = (liveState.SuspendReasons & ReasonsObjectsCannotExist) != SuspendReasons.None
            || objects.LocalPlayer is null;
        if (unsafeNow)
        {
            Settle();
            (dressing, objectPresence) = (Scene.Empty, 0f);
            return;
        }

        if (settling > TimeSpan.Zero)
        {
            settling -= framework.UpdateDelta;
            return;
        }

        Timed("Fading the scene in and out", () => FadeTheDressing(Shown));
        furnishings.Show.Tempo = lights.Show.Tempo = effects.Show.Tempo = dressing.Tempo;
        var perFrame = ObjectsPerFrame();
        var arrived = furnishingsComing.Next(dressing.Furnishings, perFrame);
        IReadOnlyList<SceneFurnishing> placed = Preview.Count == 0 ? arrived : [.. arrived, .. Preview];
        Timed("Placing furnishings", () => furnishings.Reconcile(placed));
        Timed("Placing scenery", () => scenery.Reconcile(placed));
        Timed("Placing posters and signs", () => posters.Reconcile(placed));
        Timed("Placing models", () => models.Reconcile(placed));
        Timed("Placing lights", () => lights.Reconcile(lightsComing.Next(dressing.Lights, perFrame)));
        var admitted = effectGuard.Admit(effectsComing.Next(dressing.Effects, perFrame), framework.UpdateDelta, FlashingGranted(), FlashLimitChosen());
        Timed("Placing effects", () => effects.Reconcile(admitted));
    }

    private static void Timed(string name, Action work)
    {
        using var timed = FrameClock.Measure(name);
        work();
    }

    // What was last shown stays in place while it fades out, then is taken away.
    private void FadeTheDressing(Scene shown)
    {
        var hasObjects = !(shown.Furnishings.IsEmpty && shown.Lights.IsEmpty && shown.Effects.IsEmpty);
        var wanted = hasObjects && IsWithinSightOfTheStage;
        if (wanted)
        {
            dressing = shown;
        }

        var step = (float)(framework.UpdateDelta.TotalSeconds / ObjectFade.TotalSeconds);
        objectPresence = Math.Clamp(objectPresence + (wanted ? step : -step), 0f, 1f);
        if (!wanted && objectPresence <= 0f)
        {
            dressing = Scene.Empty;
        }

        var eased = objectPresence * objectPresence * (3f - 2f * objectPresence);
        var nearness = liveState.YardAnchor is null || liveState.YardWeight <= 0f ? 1f : liveState.YardWeight;
        furnishings.Presence = scenery.Presence = posters.Presence = models.Presence = eased;
        lights.Presence = eased * nearness * Limiter.LightStrength(isOnLoan);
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
