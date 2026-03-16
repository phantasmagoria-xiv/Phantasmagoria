using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Commands;

internal sealed record PhantasmWindows(Action OpenTheRightOne, Action ToggleStudio, Action TogglePlaybill, Action ToggleSettings);

internal sealed class PhantasmCommand : IDisposable
{
    private const string Name = "/phantasm";
    private const string Help = "Open Phantasmagoria: the studio for hosts, the playbill for guests. \"/phantasm off\" restores the real world at once; \"/phantasm on\" allows scenes again; \"/phantasm playbill\" shows who is changing what here; \"/phantasm leave\" leaves the venue you are in; \"/phantasm studio\" opens the studio; \"/phantasm settings\" opens settings and your Lantern account.";

    private readonly ICommandManager commands;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly PhantasmWindows windows;
    private readonly Action leaveTheVenue;

    public PhantasmCommand(
        ICommandManager commands,
        PanicLatch panic,
        CrashMarker crashMarker,
        PhantasmWindows windows,
        Action leaveTheVenue)
    {
        this.windows = windows;
        this.leaveTheVenue = leaveTheVenue;
        this.commands = commands;
        this.panic = panic;
        this.crashMarker = crashMarker;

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
                windows.TogglePlaybill();
                break;
            case "leave":
                leaveTheVenue();
                break;
            case "studio":
                windows.ToggleStudio();
                break;
            case "settings":
            case "lantern":
                windows.ToggleSettings();
                break;
            default:
                windows.OpenTheRightOne();
                break;
        }
    }
}
