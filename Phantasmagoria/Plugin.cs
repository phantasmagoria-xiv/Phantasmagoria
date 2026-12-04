using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Phantasmagoria.Commands;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Housing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Widgets;
using Phantasmagoria.Safety;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui;
using Phantasmagoria.Ui.Settings;
using Usher;

namespace Phantasmagoria;

public sealed class Plugin : IDalamudPlugin
{
    private const string CrashMarkerFileName = "live.marker";
    private const string ReleaseNotesSeenFileName = "release-notes.txt";
    private const string DiscordInvitePage = "v1/auth/discord/invite";
    private const string TutorialFolderName = "tutorials";
    private const string TutorialProgressFileName = "tutorial-progress.json";
    private const string PictureFolderName = "pictures";
    private const string ModelFolderName = "models";
    private const string SceneryCatalogueFileName = "scenery.json";
    private const string AssetFolderName = "assets";
    private const string TableauFolderName = "tableaux";
    private const string LanternSettingsFileName = "lantern.json";
    private const string ConsentFileName = "consent.json";
    private const string LoadingFileName = "loading.json";
    private const string VenueFolderName = "venues";
    private const int TransitionLogCapacity = 30;

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly WindowSystem windows = new("Phantasmagoria");
    private readonly StudioSuite suite;
    private readonly LiveStateController liveState;
    private readonly SceneRealiser realiser;
    private readonly PlacementTool placement;
    private readonly LanternLink lantern;
    private readonly ProjectionAnchors anchors;
    private readonly AnchorMarkers markers;
    private static readonly TimeSpan EstateReadingInterval = TimeSpan.FromSeconds(30);
    private readonly IPlayerState playerState;
    private readonly IObjectTable objects;
    private ulong vouchingAs;
    private bool hasVouched;
    private DateTime? lookedForEstatesAt;
    private readonly TableauSharing sharing;
    private readonly ClientReporter reporter;
    private readonly CueDeck cueDeck;
    private readonly ClubKit clubKit;
    private readonly PlaybillEntry playbillEntry;
    private readonly GroupChoiceSync groupChoices;
    private readonly LiveLink liveLink;
    private readonly IFramework framework;
    private readonly IChatGui chat;
    private readonly EnvironmentStateHook environmentHook;
    private readonly WeatherEffectsStage weatherEffects;
    private readonly TimeAndWeatherHooks timeAndWeatherHooks;
    private readonly CharacterEffectDetacher effectDetacher;
    private readonly GoboProjector gobos;
    private readonly PictureCache pictures;
    private readonly CacheFolder cache;
    private readonly SceneryCatalogue sceneryCatalogue;
    private readonly PenumbraLink penumbra;
    private readonly CoveredItems coveredItems;
    private readonly MovingTextures movingOnPosters;
    private readonly MovingTextures movingOnFurnishings;
    private readonly MovingTextures movingOnModels;
    private readonly ModelCache groupModels;
    private readonly ModelPortraits portraits;
    private readonly SignPanels signs;
    private readonly WorkshopCache workshop;
    private readonly ModelStage modelStage;
    private readonly PhantasmCommand command;
    private readonly TutorialGuide usher;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IChatGui chat,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDtrBar dtrBar,
        ICondition condition,
        IObjectTable objects,
        IDataManager data,
        ISigScanner scanner,
        IGameInteropProvider interop,
        IGameGui gameGui,
        ITextureProvider textures,
        ITextureReadbackProvider readback,
        IKeyState keys,
        ITargetManager targets,
        IGameConfig gameConfig,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.framework = framework;
        this.chat = chat;
        this.playerState = playerState;
        this.objects = objects;

        var capabilities = new CapabilityRegistry();
        var director = new EnvironmentDirector();
        var panic = new PanicLatch();
        var crashMarker = new CrashMarker(Path.Combine(pluginInterface.ConfigDirectory.FullName, CrashMarkerFileName));
        var transitions = new TransitionLog(TransitionLogCapacity, () => DateTimeOffset.UtcNow);
        WarmUpTheCodecs();
        cache = new CacheFolder(new LoadingChoicesStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, LoadingFileName), log), pluginInterface.ConfigDirectory.FullName, log);
        var furnishingCatalogue = new FurnishingCatalogue(data);
        sceneryCatalogue = new SceneryCatalogue(Path.Combine(pluginInterface.ConfigDirectory.FullName, SceneryCatalogueFileName), data, log);
        var scenery = new SceneryStage(sceneryCatalogue, capabilities, transitions, log);
        lantern = new LanternLink(
            new LanternSettingsStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, LanternSettingsFileName), log),
            Dalamud.Utility.Util.OpenLink,
            log);
        pictures = new PictureCache(cache.PathOf(PictureFolderName), lantern, () => sharing?.VenueHere?.VenueId, log);
        gobos = new GoboProjector(textures, data, pictures, log);
        penumbra = new PenumbraLink(pluginInterface, log);
        var pictureFiles = new PictureTextures(cache.PathOf(AssetFolderName), textures, readback, pictures);
        var posterAssets = new PosterAssets(data, pictureFiles, penumbra, log);
        coveredItems = new CoveredItems(data, pictureFiles, penumbra, log);
        movingOnPosters = new MovingTextures(gobos, pictureFiles);
        movingOnFurnishings = new MovingTextures(gobos, pictureFiles);
        var furnishings = new FurnishingStage(new SharedGroupFunctions(scanner, capabilities), furnishingCatalogue, coveredItems, movingOnFurnishings, capabilities, transitions, log);
        var posters = new PosterStage(posterAssets, signs = new SignPanels(data, pictureFiles, log), movingOnPosters, capabilities, transitions, log);
        groupModels = new ModelCache(cache.PathOf(ModelFolderName), lantern, () => sharing?.VenueHere?.VenueId, log);
        (furnishingCatalogue.PictureName, furnishingCatalogue.ModelName) = (pictures.NameOf, groupModels.NameOf);
        furnishingCatalogue.NamesKnown = () => (pictures.NamesKnown, groupModels.NamesKnown);
        portraits = new ModelPortraits(groupModels, pictures, textures, readback, log);
        var modelAssets = new ModelAssets(data, pictureFiles, groupModels, penumbra, log);
        movingOnModels = new MovingTextures(gobos, pictureFiles);
        var models = modelStage = new ModelStage(modelAssets, movingOnModels, capabilities, transitions, log);
        gobos.Forgot = gone =>
        {
            posters.Unpicture(gone);
            models.TakeDown(gone);
            foreach (var digest in gone)
            {
                coveredItems.Forget(digest);
                pictureFiles.Forget(digest);
            }
        };
        var lights = new LightStage(new LightFunctions(scanner, capabilities), gobos, capabilities, transitions, log);
        effectDetacher = new CharacterEffectDetacher(scanner, interop, capabilities, log);
        var effects = new EffectStage(scanner, capabilities, transitions, data, effectDetacher, new EffectRecolours(cache.PathOf(AssetFolderName), data, penumbra, log), new QuietEffects(cache.PathOf(AssetFolderName), data, penumbra, log), log);

        var locator = new StageLocator(clientState, playerState, data);
        liveState = new LiveStateController(
            framework,
            clientState,
            new PlayContextReader(clientState, condition),
            panic,
            crashMarker,
            director,
            [furnishings, scenery, posters, models, lights, effects],
            locator,
            objects);
        anchors = new ProjectionAnchors(lantern, locator, new ExclusionReader(data, log), objects);
        weatherEffects = new WeatherEffectsStage(scanner, framework, objects, director, capabilities, log);
        environmentHook = new EnvironmentStateHook(scanner, interop, capabilities, director, weatherEffects, log);
        timeAndWeatherHooks = new TimeAndWeatherHooks(scanner, interop, capabilities, director, log);

        var weathers = new WeatherCatalogue(data);
        var selection = new SceneSelection();
        var remote = new RemoteDirection();
        realiser = new SceneRealiser(
            framework,
            objects,
            liveState,
            director,
            remote,
            new TableauStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, TableauFolderName), log),
            new SceneEditor(),
            furnishings,
            scenery,
            posters,
            models,
            lights,
            effects);

        realiser.SiteHere = () => anchors.Here;
        realiser.KeptClearOf = () => anchors.KeptClearHere;
        placement = new PlacementTool(gameGui);

        liveLink = new LiveLink(lantern, log);
        var consent = new ConsentGate(new ConsentStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, ConsentFileName), log));
        markers = new AnchorMarkers(anchors, consent, penumbra);
        realiser.Markers = () => markers.Shown;
        workshop = new WorkshopCache(lantern, () => sharing?.VenueHere is { Access: VenueAccess.Member, TroupeId: var troupe } && troupe != Guid.Empty ? troupe : null);
        pictures.Workshop = groupModels.Workshop = workshop;
        consent.AdultChosen += lantern.ShowAdult;
        realiser.Admit = scene => workshop.Applied(consent.Admit(scene), consent.Book.Grants.Adult && lantern.Me?.IsAdult == true).Without(selection.Hidden);
        realiser.ObjectsPerFrame = () => cache.Choices.ObjectsPerFrame;
        var venues = new VenueCache(cache.PathOf(VenueFolderName), log) { Warm = scene => WarmUp(scene, sceneryCatalogue, groupModels) };
        sharing = new TableauSharing(
            framework,
            lantern,
            liveLink,
            realiser,
            new SharedCopyStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, TableauFolderName), log),
            consent,
            venues);
        sharing.PreloadTheWard = () => cache.Choices.PreloadTheWard;
        sharing.SitesHere = () => anchors.Lantern.Sites;
        reporter = new ClientReporter(framework, lantern, sharing, consent, realiser, capabilities);
        groupChoices = new GroupChoiceSync(framework, lantern, consent);
        cueDeck = new CueDeck(realiser, sharing, director) { RestingStateOf = model => furnishingCatalogue.StatesOf(model).Resting };
        realiser.Perform = cueDeck.Perform;
        realiser.Performed = () => cueDeck.PerformedLook;
        var showTime = new ShowTime { ServerMs = () => sharing.ServerTimeMs };
        furnishings.Show = scenery.Show = posters.Show = models.Show = lights.Show = effects.Show = showTime;
        lights.FlashingGranted = furnishings.FlashingGranted = posters.FlashingGranted = models.FlashingGranted = () => consent.Granted.Flashing;
        environmentHook.FlashingGranted = realiser.FlashingGranted = weatherEffects.FlashingGranted = () => consent.Granted.Flashing;
        lights.FlashLimitChosen = furnishings.FlashLimitChosen = posters.FlashLimitChosen = models.FlashLimitChosen = environmentHook.FlashLimitChosen = realiser.FlashLimitChosen = weatherEffects.FlashLimitChosen = () => consent.Book.FlashLimit;
        weatherEffects.Land = () => realiser.Land;
        clubKit = new ClubKit(realiser, sharing, consent, showTime, lights, effects);

        suite = new StudioSuite(
            pluginInterface.ConfigDirectory.FullName,
            windows,
            pluginInterface.UiBuilder,
            log,
            keys,
            gameGui,
            targets,
            gameConfig,
            textures,
            objects,
            playerState,
            data,
            capabilities,
            director,
            remote,
            timeAndWeatherHooks,
            weathers,
            liveState,
            panic,
            crashMarker,
            transitions,
            realiser,
            selection,
            placement,
            furnishingCatalogue,
            furnishings,
            lights,
            effects,
            lantern,
            sharing,
            consent,
            cueDeck,
            clubKit,
            pictures,
            sceneryCatalogue,
            () => posterAssets.WhyNot,
            coveredItems,
            groupModels,
            portraits,
            () => modelAssets.WhyNot,
            signs,
            cache,
            venues,
            workshop,
            anchors);
        framework.Update += TellLanternWhereWeAre;
        playbillEntry = new PlaybillEntry(dtrBar, framework, consent, suite.Playbill.Toggle);
        command = new PhantasmCommand(
            commands,
            panic,
            crashMarker,
            new PhantasmWindows(suite.ToggleTheRightWindow, suite.Shells.Toggle, suite.Playbill.Toggle, suite.Settings.Toggle, suite.Setup.Toggle, suite.UseLayout, suite.ShowStages),
            consent.Leave,
            ShowForMacros(),
            chat,
            AskToPair);

        var releaseNotes = new ReleaseNotesWindow(Path.Combine(pluginInterface.ConfigDirectory.FullName, ReleaseNotesSeenFileName), log);
        windows.AddWindow(releaseNotes);
        suite.Settings.ShowReleaseNotes = releaseNotes.Bring;
        suite.Settings.OpenDiscord = () => lantern.OpenLightbox(DiscordInvitePage);
        suite.Setup.OpenDiscord = suite.Settings.OpenDiscord;
        // The tutorials that ship with the plugin, and any dropped into the config folder.
        usher = new TutorialGuide(new GuideOptions
        {
            Name = "Phantasmagoria",
            Folders = [Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, TutorialFolderName), Path.Combine(pluginInterface.ConfigDirectory.FullName, TutorialFolderName)],
            ProgressFile = Path.Combine(pluginInterface.ConfigDirectory.FullName, TutorialProgressFileName),
            Log = message => log.Warning(message),
        });
        var tutorials = new TutorialsWindow(usher, log);
        windows.AddWindow(tutorials);
        suite.Settings.ShowMeAround = suite.OpenTutorials = tutorials.Bring;
        Kit.Mark = usher.Mark;
        pluginInterface.UiBuilder.Draw += usher.Draw;
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.Draw += suite.DrawInTheWorld;
        pluginInterface.UiBuilder.OpenMainUi += suite.ToggleTheRightWindow;
        pluginInterface.UiBuilder.OpenConfigUi += suite.Settings.Toggle;
    }

    // From chat, a handle is asked for as from the Pairs tab, which opens to show how it went.
    private string? AskToPair(string typed)
    {
        var handle = Pair.Tidied(typed);
        if (lantern.State != LinkState.Linked)
        {
            return "link this device first: /phantasm setup";
        }

        if (!Pair.LooksLikeAHandle(handle))
        {
            return "a handle looks like PHM-ABC234.";
        }

        if (handle == lantern.Me?.Account.Handle)
        {
            return "that's your own handle.";
        }

        lantern.AskToPair(handle);
        suite.Settings.Show<PairsPage>();
        return null;
    }

    private PhantasmShow ShowForMacros()
    {
        // A guest is not told which cues a venue has, even by a command that fails.
        string? Named(string label, Func<Guid, bool> act)
        {
            if (sharing.IsClosedHere)
            {
                return cueDeck.WhyNotFire;
            }

            var cue = Core.Macros.CueCommand.Named(cueDeck.Cues.ThatHaveNames(), label);
            return cue is null ? $"no cue called \"{label}\" here." : Done(act(cue.Id));
        }

        string? Done(bool done) => done ? null : cueDeck.WhyNotFire ?? "that can't be done right now.";

        string? Blackout()
        {
            if (sharing.IsClosedHere)
            {
                return cueDeck.WhyNotFire;
            }

            var cue = Core.Studio.Blackout.In(cueDeck.Cues);
            return cue is null ? "no Blackout cue yet. Press Blackout on the cue pad to make one." : Done(cueDeck.Fire(cue.Id));
        }

        return new PhantasmShow(
            label => Named(label, cueDeck.Fire),
            label => Named(label, id => cueDeck.Stop(id)),
            () => Done(cueDeck.StopAll()),
            () => Done(cueDeck.ResetToBase()),
            Blackout);
    }

    private void TellLanternWhereWeAre(IFramework _)
    {
        using var timed = FrameClock.Measure("Lantern");
        lantern.Notice(liveState.Location, playerState.ContentId, LocalAccount.Of(objects));
        anchors.Follow(liveState.Location);
        markers.Follow();
        lantern.KeepAnnouncementsCurrent(announcement => chat.Print(AnnouncementBanner.ChatLine(announcement)));
        VouchForTheHousesOfThisCharacter();
        suite.Setup.OfferOnFirstRun();
        suite.MacroIconKeeper.Look();
        if (groupModels.DropTakenDown() is { Count: > 0 } gone)
        {
            modelStage.TakeDown(gone);
        }
    }

    // The first scene read pays for setting up the readers. That happens here, away from the frame, not on arrival.
    private static void WarmUpTheCodecs() => Task.Run(() =>
    {
        TableauCodec.FromJson(TableauCodec.ToJson(Scene.Empty));
        TableauWire.FromBytes(TableauWire.ToBytes(Scene.Empty));
        SharedCopy.DigestOf(Scene.Empty);
    });

    // What a kept venue scene will need, read ahead so arriving there doesn't wait on it.
    private static void WarmUp(Scene scene, SceneryCatalogue scenery, ModelCache models)
    {
        foreach (var model in scene.Furnishings.Select(item => item.Model))
        {
            if (model is { IsScenery: true, ScenePath: { } path })
            {
                scenery.BoundsOf(path);
            }
            else if (model is { IsMade: true, Shape: { } shape })
            {
                models.ShapeOf(shape);
            }
        }
    }

    // Once for each login, and again every so often until the game has the estates to hand.
    private void VouchForTheHousesOfThisCharacter()
    {
        var playing = playerState.ContentId;
        if (playing != vouchingAs)
        {
            (vouchingAs, hasVouched, lookedForEstatesAt) = (playing, false, null);
        }

        if (playing == 0 || hasVouched || !lantern.CanVouch || DateTime.UtcNow - lookedForEstatesAt < EstateReadingInterval)
        {
            return;
        }

        lookedForEstatesAt = DateTime.UtcNow;
        var estates = OwnedEstates.ToVouchFor(EstateReader.Read());
        if (estates.Count > 0)
        {
            lantern.VouchFor(estates);
            hasVouched = true;
        }
    }

    public void Dispose()
    {
        portraits.Dispose();
        pluginInterface.UiBuilder.OpenConfigUi -= suite.Settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi -= suite.ToggleTheRightWindow;
        pluginInterface.UiBuilder.Draw -= suite.DrawInTheWorld;
        pluginInterface.UiBuilder.Draw -= windows.Draw;

        framework.Update -= TellLanternWhereWeAre;
        playbillEntry.Dispose();
        groupChoices.Dispose();
        reporter.Dispose();
        sharing.Dispose();
        liveLink.Dispose();
        lantern.Dispose();
        command.Dispose();
        windows.RemoveAllWindows();
        realiser.Dispose();
        liveState.Dispose();
        movingOnPosters.Dispose();
        movingOnFurnishings.Dispose();
        movingOnModels.Dispose();
        penumbra.Dispose();
        environmentHook.Dispose();
        weatherEffects.Dispose();
        timeAndWeatherHooks.Dispose();
        effectDetacher.Dispose();
        gobos.Dispose();
        pluginInterface.UiBuilder.Draw -= usher.Draw;
        usher.Dispose();
    }
}
