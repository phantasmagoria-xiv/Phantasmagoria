using System.Text.RegularExpressions;
using Phantasmagoria.Core.Cues;

namespace Phantasmagoria.Core.Macros;

public readonly record struct CueAsk(bool Stops, string Label);

// The words after "/phantasm" that fire or stop a cue by its label, read and written the same way.
public static partial class CueCommand
{
    public const string Blackout = "/phantasm blackout";
    public const string StopAll = "/phantasm stopall";
    public const string Reset = "/phantasm reset";

    public static string Firing(string label) => $"/phantasm cue \"{label}\"";

    public static string Stopping(string label) => $"/phantasm cue stop \"{label}\"";

    // A label in quotes is taken whole, so a cue called "stop the music" can still be fired.
    public static CueAsk? Read(string? arguments)
    {
        if (!TakeWord((arguments ?? string.Empty).Trim(), "cue", out var asked))
        {
            return null;
        }

        return asked[0] != '"' && TakeWord(asked, "stop", out var stopped)
            ? new CueAsk(true, Unquoted(stopped))
            : new CueAsk(false, Unquoted(asked));
    }

    // The first cue of that label, whatever its capitals. Failing that, whatever its spacing.
    public static Cue? Named(IReadOnlyList<Cue> cues, string label) =>
        cues.FirstOrDefault(cue => string.Equals(cue.Label, label, StringComparison.OrdinalIgnoreCase))
        ?? cues.FirstOrDefault(cue => string.Equals(Spaced(cue.Label), Spaced(label), StringComparison.OrdinalIgnoreCase));

    // The game rewrites <t>, <wait.3> and the like inside a macro before the plugin is handed the line.
    public static bool IsRewrittenByMacros(string label) => Placeholder().IsMatch(label);

    private static bool TakeWord(string text, string word, out string rest)
    {
        rest = string.Empty;
        if (text.Length <= word.Length || !text.StartsWith(word, StringComparison.OrdinalIgnoreCase) || !char.IsWhiteSpace(text[word.Length]))
        {
            return false;
        }

        rest = text[word.Length..].Trim();
        return rest.Length > 0;
    }

    private static string Unquoted(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;

    private static string Spaced(string text) => Spaces().Replace(text.Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("<[^<>]+>")]
    private static partial Regex Placeholder();
}
