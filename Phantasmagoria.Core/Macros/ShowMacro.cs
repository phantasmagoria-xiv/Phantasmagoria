using System.Text;

namespace Phantasmagoria.Core.Macros;

public enum MacroDeed
{
    FireCue,
    StopCue,
    Blackout,
    StopAll,
    Reset,
}

// A game macro that asks one thing of the show: its name as the macro window would take it, and its lines.
public sealed record ShowMacro(string Name, IReadOnlyList<string> Lines)
{
    public string Text => string.Join('\n', Lines);

    // A named icon is the macro's first line, as the game asks of /micon. What the macro does comes after it.
    public static ShowMacro For(MacroDeed deed, string label = "", string? name = null, MacroIconPick? icon = null) =>
        new(
            TidiedName(name) is { Length: > 0 } given ? given : NameFor(deed, label),
            icon?.Line is { } shown ? [shown, LineFor(deed, label)] : [LineFor(deed, label)]);

    public static string NameFor(MacroDeed deed, string label = "") => TidiedName(deed switch
    {
        MacroDeed.FireCue => label,
        MacroDeed.StopCue => $"Stop {label}",
        MacroDeed.Blackout => "Blackout",
        MacroDeed.StopAll => "Stop all",
        _ => "Reset to base",
    });

    public static string Does(MacroDeed deed, string label = "") => deed switch
    {
        MacroDeed.FireCue => $"Fires the cue \"{label}\" for everyone here, same as clicking its pad.",
        MacroDeed.StopCue => $"Stops the cue \"{label}\" for everyone here.",
        MacroDeed.Blackout => "Takes every light on the stage down to nothing and holds it there, same as the Blackout button.",
        MacroDeed.StopAll => "Cuts straight back to the stage as it's dressed, same as Stop all.",
        _ => "Lets every cue go and fades the stage back to how it's dressed, same as Reset to base.",
    };

    // Why the macro would not find its cue, when it would not.
    public static string? WhyNot(MacroDeed deed, string label) =>
        deed is MacroDeed.FireCue or MacroDeed.StopCue && CueCommand.IsRewrittenByMacros(label)
            ? "The game rewrites words in <angle brackets> inside macros, so the macro wouldn't find this cue. Rename the cue first."
            : null;

    public static string TidiedName(string? name)
    {
        var plain = new StringBuilder();
        var letters = 0;
        var gapPending = false;
        foreach (var letter in (name ?? string.Empty).EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(letter) || Rune.IsControl(letter) || letter == Rune.ReplacementChar)
            {
                gapPending = plain.Length > 0;
                continue;
            }

            var needed = gapPending ? 2 : 1;
            if (letters + needed > MacroLimits.NameLength)
            {
                break;
            }

            if (gapPending)
            {
                plain.Append(' ');
                gapPending = false;
            }

            plain.Append(letter.ToString());
            letters += needed;
        }

        return plain.ToString();
    }

    private static string LineFor(MacroDeed deed, string label) => deed switch
    {
        MacroDeed.FireCue => CueCommand.Firing(label),
        MacroDeed.StopCue => CueCommand.Stopping(label),
        MacroDeed.Blackout => CueCommand.Blackout,
        MacroDeed.StopAll => CueCommand.StopAll,
        _ => CueCommand.Reset,
    };
}
