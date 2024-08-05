using Dalamud.Game;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Phantasmagoria.Commands;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui;

namespace Phantasmagoria;

public sealed class Plugin : IDalamudPlugin
{
    private const string CrashMarkerFileName = "live.marker";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly WindowSystem windows = new("Phantasmagoria");
    private readonly ProofWindow proofWindow;
    private readonly LiveStateController liveState;
    private readonly EnvironmentStateHook environmentHook;
    private readonly PhantasmCommand command;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IFramework framework,
        IClientState clientState,
        ICondition condition,
        ISigScanner scanner,
        IGameInteropProvider interop,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;

        var capabilities = new CapabilityRegistry();
        var director = new EnvironmentDirector();
        var panic = new PanicLatch();
        var crashMarker = new CrashMarker(Path.Combine(pluginInterface.ConfigDirectory.FullName, CrashMarkerFileName));

        liveState = new LiveStateController(
            framework,
            new PlayContextReader(clientState, condition),
            panic,
            crashMarker,
            director);
        environmentHook = new EnvironmentStateHook(scanner, interop, capabilities, director, log);

        proofWindow = new ProofWindow(
            new SafetySection(capabilities, liveState, panic, crashMarker),
            new EnvironmentSection(capabilities, director, liveState));
        windows.AddWindow(proofWindow);
        command = new PhantasmCommand(commands, panic, crashMarker, proofWindow.Toggle);

        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenMainUi += proofWindow.Toggle;
    }

    public void Dispose()
    {
        pluginInterface.UiBuilder.OpenMainUi -= proofWindow.Toggle;
        pluginInterface.UiBuilder.Draw -= windows.Draw;

        command.Dispose();
        windows.RemoveAllWindows();
        liveState.Dispose();
        environmentHook.Dispose();
    }
}
