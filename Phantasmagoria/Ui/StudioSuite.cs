using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Panels;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Settings;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// Every window of the plugin, put together: the hosts' studio and its panels, the guests' playbill, and settings.
internal sealed class StudioSuite
{
    private const string LookLibraryFileName = "looks.json";
    private const string PrefabLibraryFileName = "prefabs.json";
    private const string ShareCodeFolderName = "share-codes";
    private const string LayoutFileName = "studio.json";
    private const string SetupFileName = "setup.json";

    private readonly IPluginLog log;
    private readonly LanternLink lantern;
    private readonly ConsentGate consent;
    private readonly PlacementTool placement;
    private readonly GizmoOverlay gizmo;
    private readonly SelectionMarkers markers;
    private readonly StudioShortcuts shortcuts;
    private readonly Workbench bench;
    private bool overlayFaulted;

    public StudioSuite(
        string configDirectory,
        WindowSystem windows,
        IPluginLog log,
        IKeyState keys,
        IGameGui gameGui,
        ITextureProvider textures,
        IObjectTable objects,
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
        ClubKit clubKit)
    {
        this.log = log;
        this.lantern = lantern;
        this.consent = consent;
        this.placement = placement;

        var layouts = new StudioLayoutStore(Path.Combine(configDirectory, LayoutFileName), log);
        cueHotkeys = new CueHotkeys(cueDeck, keys, layouts);
        bench = new Workbench(realiser, selection, placement, objects, capabilities, furnishingCatalogue, layouts)
        {
            Shared = () => sharing.Stage,
        };
        var board = new EnvironmentBoard(bench, director, remote);
        var looks = new LookStore(Path.Combine(configDirectory, LookLibraryFileName), log);
        var master = new ShowMaster(bench, cueDeck);
        var icons = new GameIcon(textures);
        var skies = new SkyCatalogue(data);
        PanelHost? host = null;

        // The studio's panels. A new one (a timeline, a cue pad, a beat clock) is one more line here.
        IStudioPanel[] panels =
        [
            new OutlinerPanel(bench, furnishingCatalogue, icons),
            new InspectorPanel(
                bench,
                new TransformEditor(bench),
                new GroupingEditor(bench),
                new ArrayEditor(bench, gameGui),
                new EnvironmentEditor(bench, board, skies, weathers, timeAndWeather),
                new ReachEditor(bench, liveState)),
            new FurnishingBrowser(bench, furnishingCatalogue, icons),
            new LightBrowser(bench),
            new EffectBrowser(bench, new EffectCatalogue(data)),
            new PrefabBrowser(bench, furnishingCatalogue, new PrefabStore(Path.Combine(configDirectory, PrefabLibraryFileName), log)),
            new LookBrowser(bench, board, looks),
            new ShareCodePanel(bench, furnishingCatalogue, new ShareFileStore(Path.Combine(configDirectory, ShareCodeFolderName), log)),
            .. ShowPanels.For(bench, cueDeck, clubKit, master, director, skies, weathers, layouts, () => Settings!.Show<KeysPage>(), panel => host!.BringForward(panel)),
        ];

        var vouching = new HouseVouching(lantern, data);
        Setup = new SetupWindow(new SetupStore(Path.Combine(configDirectory, SetupFileName), log), lantern, consent, vouching, log, () => Studio!.IsOpen = true);
        Settings = new SettingsWindow(
            log,
            () => Studio!.IsOpen = true,
            () => Setup.IsOpen = true,
            new LanternPage(lantern, sharing, liveState, realiser, vouching),
            new SafetyPage(capabilities, liveState, panic, crashMarker, consent),
            new KeysPage(layouts, cueHotkeys, cueDeck),
            new DiagnosticsPage(liveState, realiser, objects, furnishingCatalogue, furnishings, lights, effects, transitions));
        Playbill = new PlaybillWindow(consent, realiser, lantern, log, () => Settings.IsOpen = true);

        host = new PanelHost(panels, bench, layouts, log);
        Action openSettings = () => Settings.IsOpen = true;
        Action openPlaybill = () => Playbill.IsOpen = true;
        var sharingControls = new SharingControls(bench, sharing, lantern, openSettings);
        var realWorld = new RealWorldSwitch(panic, crashMarker);
        var shelf = new LookShelf(bench, board, looks);
        var commandBox = new CommandBox(
            bench,
            new StudioCommands(bench, sharingControls, realWorld, master, cueDeck, shelf, panels, openSettings, openPlaybill, () => Setup.IsOpen = true));
        Studio = new StudioWindow(
            bench,
            new TitleBar(bench, sharing, sharingControls, commandBox, realWorld, openSettings, openPlaybill),
            new ToolRow(bench, sharingControls, shelf, master),
            new StatusBar(bench, sharing, liveState, clubKit),
            sharingControls,
            commandBox,
            host,
            openSettings,
            openPlaybill,
            log);

        gizmo = new GizmoOverlay(realiser, selection, layouts);
        markers = new SelectionMarkers(bench, gameGui);
        shortcuts = new StudioShortcuts(keys, bench);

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

    public PlaybillWindow Playbill { get; }

    private readonly CueHotkeys cueHotkeys;

    public SettingsWindow Settings { get; }

    public SetupWindow Setup { get; }

    // Asked for Phantasmagoria without saying which window: hosts get the studio, guests the playbill, and the unlinked the way to link.
    public void ToggleTheRightWindow()
    {
        Window door = FrontDoor.For(lantern.Me, consent.Visit) switch
        {
            Door.Studio => Studio,
            Door.Playbill => Playbill,
            _ => Settings,
        };
        door.Toggle();
    }

    // What the studio draws over the game itself while it is open, and the keys it listens for.
    public void DrawInTheWorld()
    {
        cueHotkeys.Hear(Studio.IsOpen && Studio.HasFocus);
        if (!Studio.IsOpen)
        {
            placement.Disarm();
            shortcuts.Listen(studioHasFocus: false);
            return;
        }

        try
        {
            // Nothing of a stage closed to the player is drawn over the world either.
            if (bench.IsClosed)
            {
                placement.Disarm();
            }
            else
            {
                gizmo.Draw();
                placement.Draw(bench.Layouts.Layout.Snapping.TurnDegrees);
                markers.Draw();
            }

            shortcuts.Listen(Studio.HasFocus);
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
