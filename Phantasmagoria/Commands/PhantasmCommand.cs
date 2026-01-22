using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Commands;

internal sealed class PhantasmCommand : IDisposable
{
    private const string Name = "/phantasm";
    private const string Help = "Open the Phantasmagoria window. \"/phantasm off\" restores the real world at once; \"/phantasm on\" allows scenes again; \"/phantasm playbill\" shows who is changing what here; \"/phantasm leave\" leaves the venue you are in.";

    private readonly ICommandManager commands;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly Action toggleWindow;
    private readonly Action togglePlaybill;
    private readonly Action leaveTheVenue;

    public PhantasmCommand(
        ICommandManager commands,
        PanicLatch panic,
        CrashMarker crashMarker,
        Action toggleWindow,
        Action togglePlaybill,
        Action leaveTheVenue)
    {
        this.togglePlaybill = togglePlaybill;
        this.leaveTheVenue = leaveTheVenue;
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
            case "playbill":
                togglePlaybill();
                break;
            case "leave":
                leaveTheVenue();
                break;
            default:
                toggleWindow();
                break;
        }
    }
}
