using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Phantasmagoria.Commands;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Housing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui;

namespace Phantasmagoria;

public sealed class Plugin : IDalamudPlugin
{
    private const string CrashMarkerFileName = "live.marker";
    private const string ReleaseNotesSeenFileName = "release-notes.txt";
    private const string LookLibraryFileName = "looks.json";
    private const string PrefabLibraryFileName = "prefabs.json";
    private const string ShareCodeFolderName = "share-codes";
    private const string TableauFolderName = "tableaux";
    private const string LanternSettingsFileName = "lantern.json";
    private const string ConsentFileName = "consent.json";
    private const int TransitionLogCapacity = 30;

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly WindowSystem windows = new("Phantasmagoria");
    private readonly ProofWindow proofWindow;
    private readonly LiveStateController liveState;
    private readonly SceneRealiser realiser;
    private readonly GizmoOverlay gizmo;
    private readonly PlacementTool placement;
    private readonly LanternLink lantern;
    private readonly IPlayerState playerState;
    private readonly TableauSharing sharing;
    private readonly PlaybillEntry playbillEntry;
    private readonly LiveLink liveLink;
    private readonly IFramework framework;
    private readonly EnvironmentStateHook environmentHook;
    private readonly TimeAndWeatherHooks timeAndWeatherHooks;
    private readonly CharacterEffectDetacher effectDetacher;
    private readonly PhantasmCommand command;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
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
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.framework = framework;
        this.playerState = playerState;

        var capabilities = new CapabilityRegistry();
        var director = new EnvironmentDirector();
        var panic = new PanicLatch();
        var crashMarker = new CrashMarker(Path.Combine(pluginInterface.ConfigDirectory.FullName, CrashMarkerFileName));
        var transitions = new TransitionLog(TransitionLogCapacity, () => DateTimeOffset.UtcNow);
        var furnishingCatalogue = new FurnishingCatalogue(data);
        var furnishings = new FurnishingStage(new SharedGroupFunctions(scanner, capabilities), furnishingCatalogue, capabilities, transitions, log);
        var lights = new LightStage(new LightFunctions(scanner, capabilities), capabilities, transitions, log);
        effectDetacher = new CharacterEffectDetacher(scanner, interop, capabilities, log);
        var effects = new EffectStage(scanner, capabilities, transitions, data, effectDetacher, log);

        liveState = new LiveStateController(
            framework,
            clientState,
            new PlayContextReader(clientState, condition),
            panic,
            crashMarker,
            director,
            [furnishings, lights, effects],
            new StageLocator(clientState, playerState, data),
            objects);
        environmentHook = new EnvironmentStateHook(scanner, interop, capabilities, director, log);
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
            lights,
            effects);

        gizmo = new GizmoOverlay(realiser, selection);
        placement = new PlacementTool(gameGui);

        lantern = new LanternLink(
            new LanternSettingsStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, LanternSettingsFileName), log),
            Dalamud.Utility.Util.OpenLink,
            log);
        framework.Update += TellLanternWhereWeAre;
        liveLink = new LiveLink(lantern, log);
        var consent = new ConsentGate(new ConsentStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, ConsentFileName), log));
        realiser.Admit = scene => consent.Admit(scene).Without(selection.Hidden);
        sharing = new TableauSharing(
            framework,
            lantern,
            liveLink,
            realiser,
            new SharedCopyStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, TableauFolderName), log),
            consent);

        proofWindow = new ProofWindow(
            new SafetySection(capabilities, liveState, panic, crashMarker),
            new LanternSection(lantern, sharing, liveState, realiser),
            new TableauSection(realiser),
            new ShareCodeSection(
                realiser,
                selection,
                furnishingCatalogue,
                new ShareFileStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, ShareCodeFolderName), log)),
            new SceneListSection(realiser, selection, furnishingCatalogue, objects, gameGui),
            new PrefabSection(
                realiser,
                selection,
                furnishingCatalogue,
                new PrefabStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, PrefabLibraryFileName), log),
                placement,
                objects),
            new YardSection(liveState, realiser, objects),
            new EnvironmentSection(
                capabilities,
                director,
                timeAndWeatherHooks,
                new SkyCatalogue(data),
                weathers,
                remote,
                realiser,
                new LookStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, LookLibraryFileName), log)),
            new FurnishingSection(capabilities, furnishingCatalogue, furnishings, realiser, selection, placement, textures, objects),
            new LightSection(capabilities, lights, realiser, selection, placement, objects),
            new EffectSection(capabilities, new EffectCatalogue(data), effects, realiser, selection, placement, objects),
            new TeardownLogSection(transitions, liveState));
        windows.AddWindow(proofWindow);
        var playbill = new PlaybillWindow(consent, realiser);
        windows.AddWindow(playbill);
        consent.Asked += () => playbill.IsOpen = true;
        playbillEntry = new PlaybillEntry(dtrBar, framework, consent, playbill.Toggle);
        command = new PhantasmCommand(commands, panic, crashMarker, proofWindow.Toggle, playbill.Toggle, consent.Leave);

        windows.AddWindow(new ReleaseNotesWindow(Path.Combine(pluginInterface.ConfigDirectory.FullName, ReleaseNotesSeenFileName), log));
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.Draw += DrawGizmoWhileEditing;
        pluginInterface.UiBuilder.OpenMainUi += proofWindow.Toggle;
    }

    private void TellLanternWhereWeAre(IFramework _) => lantern.Notice(liveState.Location, playerState.ContentId);

    private void DrawGizmoWhileEditing()
    {
        if (proofWindow.IsOpen)
        {
            gizmo.Draw();
            placement.Draw();
        }
        else
        {
            placement.Disarm();
        }
    }

    public void Dispose()
    {
        pluginInterface.UiBuilder.OpenMainUi -= proofWindow.Toggle;
        pluginInterface.UiBuilder.Draw -= DrawGizmoWhileEditing;
        pluginInterface.UiBuilder.Draw -= windows.Draw;

        framework.Update -= TellLanternWhereWeAre;
        playbillEntry.Dispose();
        sharing.Dispose();
        liveLink.Dispose();
        lantern.Dispose();
        command.Dispose();
        windows.RemoveAllWindows();
        realiser.Dispose();
        liveState.Dispose();
        environmentHook.Dispose();
        timeAndWeatherHooks.Dispose();
        effectDetacher.Dispose();
    }
}
