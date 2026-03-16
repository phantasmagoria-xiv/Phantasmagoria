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

    private readonly IPluginLog log;
    private readonly LanternLink lantern;
    private readonly ConsentGate consent;
    private readonly PlacementTool placement;
    private readonly GizmoOverlay gizmo;
    private readonly SelectionMarkers markers;
    private readonly StudioShortcuts shortcuts;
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
        ConsentGate consent)
    {
        this.log = log;
        this.lantern = lantern;
        this.consent = consent;
        this.placement = placement;

        var layouts = new StudioLayoutStore(Path.Combine(configDirectory, LayoutFileName), log);
        var bench = new Workbench(realiser, selection, placement, objects, capabilities, furnishingCatalogue, layouts);
        var board = new EnvironmentBoard(bench, director, remote);
        var icons = new GameIcon(textures);

        // The studio's panels. A new one (a timeline, a cue pad, a beat clock) is one more line here.
        IStudioPanel[] panels =
        [
            new OutlinerPanel(bench, furnishingCatalogue, icons),
            new InspectorPanel(
                bench,
                new TransformEditor(bench),
                new GroupingEditor(bench),
                new ArrayEditor(bench, gameGui),
                new EnvironmentEditor(bench, board, new SkyCatalogue(data), weathers, timeAndWeather),
                new ReachEditor(bench, liveState)),
            new FurnishingBrowser(bench, furnishingCatalogue, icons),
            new LightBrowser(bench),
            new EffectBrowser(bench, new EffectCatalogue(data)),
            new PrefabBrowser(bench, furnishingCatalogue, new PrefabStore(Path.Combine(configDirectory, PrefabLibraryFileName), log)),
            new LookBrowser(bench, board, new LookStore(Path.Combine(configDirectory, LookLibraryFileName), log)),
            new ShareCodePanel(bench, furnishingCatalogue, new ShareFileStore(Path.Combine(configDirectory, ShareCodeFolderName), log)),
        ];

        Settings = new SettingsWindow(
            log,
            () => Studio!.IsOpen = true,
            new LanternPage(lantern, sharing, liveState, realiser),
            new SafetyPage(capabilities, liveState, panic, crashMarker),
            new DiagnosticsPage(liveState, realiser, objects, furnishingCatalogue, furnishings, lights, effects, transitions));
        Playbill = new PlaybillWindow(consent, realiser, log, () => Settings.IsOpen = true);

        var host = new PanelHost(panels, bench, layouts, log);
        Studio = new StudioWindow(
            bench,
            new Toolbar(bench, sharing, lantern, panic, crashMarker, () => Settings.IsOpen = true, () => Playbill.IsOpen = true),
            new StatusBar(bench, sharing, liveState),
            host,
            sharing,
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
        consent.Asked += () => Playbill.IsOpen = true;
    }

    public StudioWindow Studio { get; }

    public PlaybillWindow Playbill { get; }

    public SettingsWindow Settings { get; }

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
        if (!Studio.IsOpen)
        {
            placement.Disarm();
            shortcuts.Listen(studioHasFocus: false);
            return;
        }

        try
        {
            gizmo.Draw();
            placement.Draw();
            markers.Draw();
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
