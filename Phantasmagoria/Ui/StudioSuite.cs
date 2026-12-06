using Dalamud.Bindings.ImGui;
using Dalamud.Game.Config;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Collision;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Macros;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Panels;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Settings;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Studio.Shells;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// Every window of the plugin, put together: the hosts' studio and its panels, the guests' playbill, and settings.
internal sealed class StudioSuite
{
    private const string LookLibraryFileName = "looks.json";
    private const string LightPresetFileName = "light-presets.json";
    private const string SnapshotFolderName = "snapshots";
    private const string PrefabLibraryFileName = "prefabs.json";
    private const string LibraryMarksFileName = "library.json";
    private const string ShareCodeFolderName = "share-codes";
    private const string LayoutFileName = "studio.json";
    private const string SetupFileName = "setup.json";
    private const string MacroIconsFileName = "macro-icons.json";
    private const string ShowingLimitsFileName = "showing.json";
    private const string WorkshopPreviewFolderName = "workshop-previews";

    private readonly IPluginLog log;
    private readonly LanternLink lantern;
    private readonly ConsentGate consent;
    private readonly PlacementTool placement;
    private readonly GizmoOverlay gizmo;
    private readonly SelectionMarkers markers;
    private readonly AnchorOutline outlines;
    private readonly WorldPicker picker;
    private readonly ActionWheel wheel;
    private readonly LayoutPrompt layoutPrompt;
    private readonly StudioShortcuts shortcuts;
    private readonly StudioEngagement engagement;
    private readonly PlacingBanner banner;
    private readonly Workbench bench;
    private readonly StudioCommands commands;
    private readonly IUiBuilder ui;
    private readonly bool staysWithTheHudHiddenAnyway;
    private bool overlayFaulted;

    public StudioSuite(
        string configDirectory,
        WindowSystem windows,
        IUiBuilder ui,
        IPluginLog log,
        IKeyState keys,
        IGameGui gameGui,
        ITargetManager targets,
        IGameConfig gameConfig,
        ITextureProvider textures,
        IObjectTable objects,
        IPlayerState player,
        IDataManager data,
        CapabilityRegistry capabilities,
        EnvironmentDirector director,
        RemoteDirection remote,
        TimeAndWeatherHooks timeAndWeather,
        WeatherCatalogue weathers,
        LiveStateController liveState,
        PanicLatch panic,
        CrashMarker crashMarker,
        TransitionLog transitions,
        SceneRealiser realiser,
        SceneSelection selection,
        PlacementTool placement,
        FurnishingCatalogue furnishingCatalogue,
        FurnishingStage furnishings,
        LightStage lights,
        EffectStage effects,
        LanternLink lantern,
        TableauSharing sharing,
        ConsentGate consent,
        CueDeck cueDeck,
        ClubKit clubKit,
        PictureCache pictures,
        SceneryCatalogue sceneryCatalogue,
        Func<string?> whyNoPosters,
        CoveredItems coveredItems,
        ModelCache models,
        ModelPortraits portraits,
        Func<string?> whyNoModels,
        SignPanels signs,
        CacheFolder cache,
        VenueCache venues,
        WorkshopCache workshop,
        ProjectionAnchors anchors)
    {
        this.log = log;
        this.ui = ui;
        staysWithTheHudHiddenAnyway = ui.DisableUserUiHide;
        this.lantern = lantern;
        this.consent = consent;
        this.placement = placement;
        Guid? TroupeHere() => sharing.VenueHere?.TroupeId is { } troupe && troupe != Guid.Empty ? troupe : null;

        var layouts = new StudioLayoutStore(Path.Combine(configDirectory, LayoutFileName), log);
        cueHotkeys = new CueHotkeys(cueDeck, keys, layouts);
        var effectCatalogue = new EffectCatalogue(data, log, new ZoneEffects(Path.Combine(configDirectory, ZoneEffects.FileName), data, log));
        var probe = new GroundProbe(log);
        bench = new Workbench(realiser, selection, placement, objects, capabilities, furnishingCatalogue, layouts)
        {
            Effects = effectCatalogue,
            Shared = () => sharing.VenueHere,
            GroundUnder = probe.HeightUnder,
            FrameCamera = Interop.Cameras.GameCamera.Frame,
        };
        realiser.Editor.Locked = () => bench.Kept.Locked;
        var noZones = new HashSet<Guid>();
        realiser.ZonesShownAnyway = () => Shells?.IsOpen == true ? bench.ZonesSeenWhileEditing : noZones;
        cueDeck.SayWhyNot = whyNot => bench.Say(whyNot, isBad: true);
        clubKit.Say = bench.Say;
        var board = new EnvironmentBoard(bench, director, remote);
        var zoneBoard = new EnvironmentBoard(bench, director, remote);
        var looks = new LookStore(Path.Combine(configDirectory, LookLibraryFileName), log);
        var master = new ShowMaster(bench, cueDeck);
        var icons = new GameIcon(textures);
        var skies = new SkyCatalogue(data);
        var borrowed = new BorrowedLooks(data, log);
        var weatherIcons = new WeatherIcons(data, icons);
        var macroIcons = new MacroIcons(data);
        var gameMacros = new GameMacros(player, gameGui, log);
        MacroIconKeeper = new MacroIconKeeper(gameMacros, macroIcons, new RememberedIconStore(Path.Combine(configDirectory, MacroIconsFileName), log), player, log);
        var macroMaker = new MacroMaker(cueDeck, gameMacros, macroIcons, icons, new MacroIconPicker(new IconCatalogue(data, macroIcons, log), icons, layouts, MacroIconKeeper), MacroIconKeeper)
        {
            CentreOn = () => Shells?.Centre,
        };
        PanelHost? host = null;
        var anchorEditor = new AnchorEditor(bench, anchors, lantern, liveState);
        var stages = new StagesLink(lantern, anchors.Lantern);
        var places = new StagePlaces(data, gameGui, () => liveState.Location.WorldId);
        var stageSettings = new StageSettings(bench, stages, anchors.Lantern, places);
        anchors.BeingWorkedOn = () => anchorEditor.WorkingOn;

        // What can be placed goes on the library's shelves, each in its group: a new asset panel is one more line there.
        var furnishingBrowser = new FurnishingBrowser(bench, furnishingCatalogue, icons);
        var sceneryBrowser = new SceneryBrowser(bench, sceneryCatalogue);
        var picturesPanel = new PicturesPanel(bench, textures, pictures, workshop, TroupeHere, page => lantern.OpenLightbox(page), whyNoPosters, new AssetUploader(lantern, UploadKind.Picture));
        var textPanel = new TextPanel(bench, signs, textures, () => whyNoPosters() is null ? null : "Text signs need the Penumbra plugin.");
        var modelsPanel = new ModelsPanel(bench, models, workshop, portraits, TroupeHere, page => lantern.OpenLightbox(page), whyNoModels, new AssetUploader(lantern, UploadKind.Model), pictures.Refresh);
        var lightBrowser = new LightBrowser(bench, new LightPresetStore(Path.Combine(configDirectory, LightPresetFileName), log));
        var lookBrowser = new LookBrowser(bench, board, looks);
        var libraryMarks = new LibraryMarkStore(Path.Combine(configDirectory, LibraryMarksFileName), log);
        var effectBrowser = new EffectBrowser(bench, effectCatalogue, libraryMarks);
        var zonesPanel = new ZonesPanel(bench);
        var prefabBrowser = new PrefabBrowser(bench, furnishingCatalogue, new PrefabStore(Path.Combine(configDirectory, PrefabLibraryFileName), log), lantern);
        var shareCodePanel = new ShareCodePanel(bench, furnishingCatalogue, new ShareFileStore(Path.Combine(configDirectory, ShareCodeFolderName), log), lantern);
        var workshopPanel = new WorkshopPanel(
            lantern,
            workshop,
            new WorkshopPreviews(cache.PathOf(WorkshopPreviewFolderName), lantern, textures),
            () => sharing.VenueHere,
            () => consent.Book.Grants.Adult,
            prefabBrowser.TakeFromTheWorkshop,
            (item, document) =>
            {
                shareCodePanel.OpenFromTheWorkshop(item, document);
                host!.BringForward(shareCodePanel);
            },
            item =>
            {
                if (item.IsModel)
                {
                    modelsPanel.Take(WorkshopCache.ModelOf(item));
                    host!.BringForward(modelsPanel);
                    return;
                }

                picturesPanel.Take(WorkshopCache.PictureOf(item));
                host!.BringForward(picturesPanel);
            },
            page => lantern.OpenLightbox(page));
        var library = new LibraryPanel(
            bench,
            libraryMarks,
            [
                new LibraryShelf(furnishingBrowser, ShelfGroup.SetDressing, scene => scene.Furnishings.Count(item => item.Model.IsHousingItem)),
                new LibraryShelf(sceneryBrowser, ShelfGroup.SetDressing, scene => scene.Furnishings.Count(item => item.Model.IsScenery)),
                new LibraryShelf(textPanel, ShelfGroup.SetDressing, scene => scene.Furnishings.Count(item => item.Model.IsText)),
                new LibraryShelf(picturesPanel, ShelfGroup.FromYourGroup, scene => scene.Furnishings.Count(item => item.Model.IsPoster) + scene.Lights.Count(light => light.Picture is not null)),
                new LibraryShelf(modelsPanel, ShelfGroup.FromYourGroup, scene => scene.Furnishings.Count(item => item.Model.IsMade)),
                new LibraryShelf(workshopPanel, ShelfGroup.FromYourGroup),
                new LibraryShelf(lightBrowser, ShelfGroup.Lighting, scene => scene.Lights.Count),
                new LibraryShelf(lookBrowser, ShelfGroup.Atmosphere),
                new LibraryShelf(zonesPanel, ShelfGroup.Atmosphere, scene => scene.Zones.Count),
                new LibraryShelf(effectBrowser, ShelfGroup.Atmosphere, scene => scene.Effects.Count),
                new LibraryShelf(prefabBrowser, ShelfGroup.Saved),
                new LibraryShelf(shareCodePanel, ShelfGroup.Saved),
            ]);

        // The Inspector's editors, made once: the card of the selection in World-first draws the short form of each.
        var cardEditors = new CardEditors(
            new TransformEditor(bench),
            new LightEditor(bench, new GoboPicker(textures, pictures, TroupeHere)),
            new FurnishingEditor(bench, new DyePicker(furnishingCatalogue)),
            new EffectEditor(bench),
            new SignEditor(bench),
            new CoverEditor(bench, textures, pictures, coveredItems, TroupeHere),
            new ZoneEditor(bench, zoneBoard, new EnvironmentEditor(bench, zoneBoard, skies, weathers, timeAndWeather, borrowed, weatherIcons, looks)),
            new StateEditor(bench, furnishingCatalogue, furnishings));

        // The studio's panels. A new one (a timeline, a cue pad, a beat clock) is one more line here.
        IStudioPanel[] panels =
        [
            new OutlinerPanel(bench, furnishingCatalogue, icons),
            new StagesPanel(stages, stageSettings, places),
            new InspectorPanel(
                bench,
                cardEditors.Transform,
                new GroupingEditor(bench),
                new ArrayEditor(bench, gameGui),
                new EnvironmentEditor(bench, board, skies, weathers, timeAndWeather, borrowed, weatherIcons, looks),
                new YardLandEditor(bench, liveState),
                anchorEditor,
                stageSettings,
                cardEditors.States,
                cardEditors.Zones,
                cardEditors.Lights,
                cardEditors.Cover,
                cardEditors.Sign,
                cardEditors.Furnishings,
                cardEditors.Effects),
            library,
            furnishingBrowser,
            sceneryBrowser,
            textPanel,
            picturesPanel,
            modelsPanel,
            workshopPanel,
            lightBrowser,
            lookBrowser,
            effectBrowser,
            zonesPanel,
            prefabBrowser,
            shareCodePanel,
            .. ShowPanels.For(bench, cueDeck, clubKit, master, director, skies, weathers, furnishingCatalogue, layouts, macroMaker, () => Settings!.Show<KeysPage>(), panel => host!.BringForward(panel)),
        ];

        var showingLimits = new ShowingLimitsStore(Path.Combine(configDirectory, ShowingLimitsFileName), log);
        realiser.Limiter.Limits = showingLimits.Load();
        var vouching = new HouseVouching(lantern, data);
        Setup = new SetupWindow(new SetupStore(Path.Combine(configDirectory, SetupFileName), log), lantern, consent, vouching, cache, log, () => Shells!.IsOpen = true, () => Playbill!.IsOpen = true) { HasPenumbra = () => whyNoPosters() is null, Layouts = layouts };
        Settings = new SettingsWindow(
            log,
            () => Shells!.IsOpen = true,
            Setup,
            new StudioPage(layouts, () => Shells!.WorldIsFaulted),
            new LanternPage(lantern, sharing, liveState, realiser, vouching, consent),
            new PairsPage(lantern),
            new SafetyPage(liveState, panic, crashMarker, consent),
            new ShowingPage(realiser.Limiter, showingLimits),
            new KeysPage(layouts, cueHotkeys, cueDeck, new RememberedIconList(MacroIconKeeper, icons)),
            new StoragePage(cache, venues, sharing, realiser),
            new DiagnosticsPage(capabilities, liveState, realiser, objects, furnishingCatalogue, furnishings, lights, effects, transitions) { HasPenumbra = () => whyNoPosters() is null });
        Playbill = new PlaybillWindow(consent, realiser, lantern, Setup, log, () => Settings.Bring(), anchors) { HasPenumbra = () => whyNoPosters() is null };

        host = new PanelHost(panels, bench, layouts, log);
        library.Host = host;
        Action openSettings = () => Settings.Bring();
        Action openPlaybill = () => Playbill.Bring();
        var sharingControls = new SharingControls(bench, sharing, lantern, openSettings);
        var realWorld = new RealWorldSwitch(panic, crashMarker);
        var shelf = new LookShelf(bench, board, looks);
        var snapshots = new SnapshotShelf(bench, new SnapshotStore(Path.Combine(configDirectory, SnapshotFolderName), log), () => sharing.IsEditingLive);
        commands = new StudioCommands(bench, sharingControls, realWorld, master, cueDeck, shelf, snapshots, panels, openSettings, openPlaybill, () => Setup.Bring(), () => OpenTutorials());
        var commandBox = new CommandBox(bench, commands);

        // The Studio's controls, each made once and drawn by whichever layout is in force.
        var where = new WhereBadge(bench, sharing, sharingControls);
        var workspaceSwitch = new WorkspaceSwitch(bench);
        var waysOut = new WaysOut(commandBox, realWorld, openSettings, openPlaybill);
        var (history, handles, place, arrange) = (new HistoryTools(bench), new HandleTools(bench), new PlaceTools(bench), new ArrangeTools(bench));
        var showControls = new ShowControls(master);
        var slots = new Slots(bench, new HudSurvey(gameGui), () => ui.ShouldUseReducedMotion);
        var console = new ShowConsole(bench, host, panels.OfType<CuePadPanel>().Single(), panels.OfType<TimelinePanel>().Single(), cueDeck, showControls, new BeatTools(clubKit) { LessMotion = () => slots.LessMotion }, slots);
        var sceneMenu = new SceneMenu(bench, sharingControls, shelf, snapshots);
        var standing = new StandingLine(bench, sharing, liveState);
        var budgets = new BudgetGauges(bench);
        var notices = new StageNotices(bench, openSettings, openPlaybill, anchorEditor);
        banner = new PlacingBanner(bench);
        Studio = new StudioWindow(
            bench,
            new TitleBar(where, workspaceSwitch, waysOut),
            new ToolRow(bench, history, handles, place, arrange, showControls, sceneMenu),
            new StatusBar(standing, budgets),
            sharingControls,
            lantern,
            host,
            notices,
            log);
        var drawers = new Drawers();
        var itemActions = new ItemActions(bench);
        gizmo = new GizmoOverlay(bench, selection, layouts);
        wheel = new ActionWheel(bench, itemActions);
        picker = new WorldPicker(bench, gameGui, targets, gizmo, probe, new FurnishingBounds(data, sceneryCatalogue, models, signs, log), wheel);
        var world = new WorldShell(
            bench,
            host,
            slots,
            new Capsules(bench, where, standing, workspaceSwitch, waysOut, sceneMenu, sharingControls, slots, () => Shells!.IsOpen = false),
            new Dock(bench, history, handles, place, arrange, sceneMenu, notices, console, slots),
            console,
            new StatusLine(bench, budgets, new LimiterShield(clubKit), lantern, slots),
            drawers,
            [.. Rails.Sides.Select(side => new Rail(side, bench, host, drawers, slots))],
            new SelectionCard(bench, gameGui, slots, itemActions, arrange, cardEditors, gizmo, picker),
            commandBox);
        Shells = new StudioShells(bench, host, Studio, world, log);

        markers = new SelectionMarkers(bench, gameGui);
        outlines = new AnchorOutline(bench, anchors, anchorEditor, consent, gameGui);
        layoutPrompt = new LayoutPrompt(
            bench,
            () => cueDeck.Playing.Count > 0,
            () => sharing is { IsLive: true, Audience: > 1 },
            () => gameConfig.TryGet(UiConfigOption.PadMode, out uint padMode) && padMode != 0);
        shortcuts = new StudioShortcuts(keys, bench);
        engagement = new StudioEngagement(Shells, bench, commandBox, gizmo, picker, wheel);
        Studio.SomethingSmallerTakesEscape = () => engagement.SomethingSmallerTakesEscape;

        windows.AddWindow(Studio);
        foreach (var floating in host.Windows)
        {
            windows.AddWindow(floating);
        }

        windows.AddWindow(Playbill);
        windows.AddWindow(Settings);
        windows.AddWindow(Setup);
        consent.Asked += () => Playbill.IsOpen = true;
    }

    public StudioWindow Studio { get; }

    // Everything the command box offers, by title.
    public IReadOnlyList<StudioAction> Actions => commands.All();

    public StudioShells Shells { get; }

    public PlaybillWindow Playbill { get; }

    private readonly CueHotkeys cueHotkeys;

    public SettingsWindow Settings { get; }

    // The list of tutorials, which the plugin makes once the Studio is built.
    public Action OpenTutorials { get; set; } = () => { };

    public SetupWindow Setup { get; }

    public MacroIconKeeper MacroIconKeeper { get; }

    // Asked for Phantasmagoria without saying which window: hosts get the studio, guests the playbill, and the unlinked the way to link.
    public void ToggleTheRightWindow()
    {
        switch (FrontDoor.For(lantern.Me, consent.Visit))
        {
            case Door.Studio:
                Shells.Toggle();
                break;
            case Door.Playbill:
                Playbill.Toggle();
                break;
            default:
                Settings.Toggle();
                break;
        }
    }

    // Asked for from chat: the Studio opens on the Stages panel. Without a link there is nothing to list.
    public string? ShowStages()
    {
        if (lantern.State != LinkState.Linked)
        {
            return "Link this device first: /phantasm setup";
        }

        if (lantern.Me is null)
        {
            return "Lantern hasn't answered yet. Try again shortly.";
        }

        Shells.IsOpen = true;
        bench.ShowPanel(Workspaces.Stages);
        return null;
    }

    // Asked for by name from chat, with the Studio open or closed.
    public void UseLayout(Shell shell)
    {
        bench.Layouts.Change(layout => layout.Wearing(shell));
        bench.Layouts.PersistChanges();
    }

    // A drag, or typing in one box, is one step to undo. Once the mouse and keys are let go the next edit is another.
    private void EndTheGestureOnceLetGo()
    {
        if (!ImGui.IsAnyItemActive() && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            bench.Editor.LetGo();
        }
    }

    // Hiding the game's HUD to see the room is when a host wants World-first most, and Dalamud would hide the Studio
    // with it. The plugin's whole interface is kept for as long as World-first is open, the Playbill with it.
    private void StayWhenTheHudIsHidden()
    {
        var stays = staysWithTheHudHiddenAnyway || (Shells.IsOpen && Shells.InForce == Shell.World);
        if (ui.DisableUserUiHide != stays)
        {
            ui.DisableUserUiHide = stays;
        }
    }

    // What the studio draws over the game itself while it is open, and the keys it listens for.
    public void DrawInTheWorld()
    {
        Shells.Follow();
        StayWhenTheHudIsHidden();
        cueHotkeys.Hear(Shells.IsEngaged);
        EndTheGestureOnceLetGo();
        Shells.Draw();
        if (!Shells.WasDrawnThisFrame)
        {
            bench.CommandBoxIsWanted = false;
        }

        if (!Shells.IsOpen)
        {
            placement.Disarm();
            shortcuts.Listen(hearsChords: false, hearsBareKeys: false);
            return;
        }

        try
        {
            bench.FollowTheSceneEvenWithNoPanelDrawn();

            // Nothing of a stage closed to the player is drawn over the world either.
            if (bench.IsClosed)
            {
                placement.Disarm();
            }
            else
            {
                // Perform shows nothing of the selection, so its handle is not left in the world to be dragged unseen.
                // Nor in Focus, which shows the scene and nothing of the Studio's.
                var showsTheSelection = bench.Workspace != Workspace.Perform && !bench.IsFocused;
                if (showsTheSelection)
                {
                    gizmo.Draw();
                }

                banner.Draw();
                outlines.Draw();
                placement.Draw(bench.Layouts.Layout.Snapping.TurnDegrees);
                if (showsTheSelection)
                {
                    markers.Draw();
                }

                // Nothing is picked in Perform, nor in the classic window, where the selection is made in the Outliner.
                if (Shells.InForce == Shell.World && showsTheSelection && bench.Stage is not null)
                {
                    picker.Draw();
                    wheel.Draw();
                }
            }

            // The window is drawn after this, so its foot is the one it had a frame ago.
            if (Shells.InForce == Shell.Classic && Studio.Centre is not null)
            {
                layoutPrompt.Draw(Studio.Foot);
            }

            engagement.Follow();
            shortcuts.Listen(engagement.HearsChords, engagement.HearsBareKeys);
            overlayFaulted = false;
        }
        catch (Exception failure)
        {
            if (!overlayFaulted)
            {
                log.Error(failure, "Could not draw the studio's handles in the world");
            }

            overlayFaulted = true;
        }
    }
}
