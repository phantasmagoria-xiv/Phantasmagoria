using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Commands;

// ShowStages answers with why not, when the Studio couldn't show them.
internal sealed record PhantasmWindows(Action OpenTheRightOne, Action ToggleStudio, Action TogglePlaybill, Action ToggleSettings, Action ToggleSetup, Action<Shell> UseLayout, Func<string?> ShowStages);

// What a macro on a hotbar can ask of the show. Each answers with why not, when it could not.
internal sealed record PhantasmShow(Func<string, string?> Fire, Func<string, string?> Stop, Func<string?> StopAll, Func<string?> Reset, Func<string?> Blackout);

internal sealed class PhantasmCommand : IDisposable
{
    private const string Name = "/phantasm";
    private const string Help = "Opens Phantasmagoria: the Studio for hosts, the Playbill for guests. \"/phantasm off\" hides everything Phantasmagoria shows you at once. \"/phantasm on\" allows scenes again. \"/phantasm playbill\" shows who's changing what you see here. \"/phantasm leave\" leaves the venue you're in. \"/phantasm studio\" opens the Studio. \"/phantasm stages\" lists your stages and their settings. \"/phantasm layout classic\" and \"/phantasm layout world\" choose the Studio's layout. \"/phantasm settings\" opens Settings and your Lantern account. \"/phantasm setup\" helps you link this device and add your character. \"/phantasm pair <handle>\" asks to pair with someone, so each of you sees the changes at the other's own house. For hosts' macros: \"/phantasm cue <name>\" fires a cue and \"/phantasm cue stop <name>\" stops it. \"/phantasm blackout\", \"/phantasm stopall\" and \"/phantasm reset\" work like their buttons.";

    private readonly ICommandManager commands;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;
    private readonly PhantasmWindows windows;
    private readonly Action leaveTheVenue;
    private readonly PhantasmShow show;
    private readonly IChatGui chat;
    private readonly Func<string, string?> askToPair;

    public PhantasmCommand(
        ICommandManager commands,
        PanicLatch panic,
        CrashMarker crashMarker,
        PhantasmWindows windows,
        Action leaveTheVenue,
        PhantasmShow show,
        IChatGui chat,
        Func<string, string?> askToPair)
    {
        this.askToPair = askToPair;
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
        if (CueCommand.Read(asked) is { } cue)
        {
            Say(cue.Stops ? show.Stop(cue.Label) : show.Fire(cue.Label));
            return;
        }

        if (asked.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["layout", .. var named])
        {
            if (ShellNames.Read(named.FirstOrDefault() ?? string.Empty) is { } shell)
            {
                windows.UseLayout(shell);
            }
            else
            {
                Say("To choose the Studio's layout, type /phantasm layout classic or /phantasm layout world.");
            }

            return;
        }

        if (asked.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries) is [var first, .. var handle] && first.Equals("pair", StringComparison.OrdinalIgnoreCase))
        {
            Say(askToPair(handle.FirstOrDefault() ?? string.Empty));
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
            case "stages":
                Say(windows.ShowStages());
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
