using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Commands;

internal sealed class PhantasmCommand : IDisposable
{
    private const string Name = "/phantasm";
    private const string Help = "Open the Phantasmagoria window. \"/phantasm off\" restores the real world at once; \"/phantasm on\" allows scenes again.";

    private readonly ICommandManager commands;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly Action toggleWindow;

    public PhantasmCommand(ICommandManager commands, PanicLatch panic, CrashMarker crashMarker, Action toggleWindow)
    {
        this.commands = commands;
        this.panic = panic;
        this.crashMarker = crashMarker;
        this.toggleWindow = toggleWindow;

        commands.AddHandler(Name, new CommandInfo(Handle) { HelpMessage = Help });
    }

    public void Dispose() => commands.RemoveHandler(Name);

    private void Handle(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
        {
            case "off":
                panic.Engage();
                break;
            case "on":
                panic.Release();
                crashMarker.AcknowledgeCrash();
                break;
            default:
                toggleWindow();
                break;
        }
    }
}
