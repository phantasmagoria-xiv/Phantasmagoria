using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Commands;

internal sealed record PhantasmWindows(Action OpenTheRightOne, Action ToggleStudio, Action TogglePlaybill, Action ToggleSettings, Action ToggleSetup);

// What a macro on a hotbar can ask of the show. Each answers with why not, when it could not.
internal sealed record PhantasmShow(Func<string, string?> Fire, Func<string, string?> Stop, Func<string?> StopAll, Func<string?> Reset, Func<string?> Blackout);

internal sealed class PhantasmCommand : IDisposable
{
    private const string Name = "/phantasm";
    private const string Help = "Open Phantasmagoria: the studio for hosts, the playbill for guests. \"/phantasm off\" restores the real world at once; \"/phantasm on\" allows scenes again; \"/phantasm playbill\" shows who is changing what here; \"/phantasm leave\" leaves the venue you are in; \"/phantasm studio\" opens the studio; \"/phantasm settings\" opens settings and your Lantern account; \"/phantasm setup\" walks through setting the plugin up. Hosts, for macros: \"/phantasm cue <name>\" fires a cue, \"/phantasm cue stop <name>\" stops it, \"/phantasm blackout\", \"/phantasm stopall\" and \"/phantasm reset\".";

    private readonly ICommandManager commands;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly PhantasmWindows windows;
    private readonly Action leaveTheVenue;
    private readonly PhantasmShow show;
    private readonly IChatGui chat;

    public PhantasmCommand(
        ICommandManager commands,
        PanicLatch panic,
        CrashMarker crashMarker,
        PhantasmWindows windows,
        Action leaveTheVenue,
        PhantasmShow show,
        IChatGui chat)
    {
        this.show = show;
        this.chat = chat;
        this.windows = windows;
        this.leaveTheVenue = leaveTheVenue;
        this.commands = commands;
        this.panic = panic;
        this.crashMarker = crashMarker;

        commands.AddHandler(Name, new CommandInfo(Handle) { HelpMessage = Help });
    }

    public void Dispose() => commands.RemoveHandler(Name);

    private void Say(string? whyNot)
    {
        if (whyNot is not null)
        {
            chat.PrintError($"Phantasmagoria: {whyNot}");
        }
    }

    private void Handle(string command, string arguments)
    {
        var asked = arguments.Trim();
        if (asked.StartsWith("cue ", StringComparison.OrdinalIgnoreCase))
        {
            var named = asked[4..].Trim().Trim('"');
            Say(named.StartsWith("stop ", StringComparison.OrdinalIgnoreCase) ? show.Stop(named[5..].Trim().Trim('"')) : show.Fire(named));
            return;
        }

        switch (asked.ToLowerInvariant())
        {
            case "blackout":
                Say(show.Blackout());
                break;
            case "stopall":
                Say(show.StopAll());
                break;
            case "reset":
                Say(show.Reset());
                break;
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
            case "setup":
                windows.ToggleSetup();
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
