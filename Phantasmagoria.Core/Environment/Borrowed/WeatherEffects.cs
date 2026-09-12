namespace Phantasmagoria.Core.Environment.Borrowed;

// What a weather's effect files show, in words a host would use, and what a borrowed look leaves behind because of
// them. Every effect a weather plays is an ordinary file under bgcommon/nature/vfx/eff/, the same in every zone, but
// the game plays it only for that weather in that zone, so it can come along only as an effect placed in the scene.
public static class WeatherEffects
{
    private const string Folder = "bgcommon/nature/vfx/eff/";

    // By the four letters after the family prefix (we_, ce_): we_bolt04f_o is lightning. Only the ones that are plain
    // from the files are named.
    private static readonly (string Stem, string Name)[] Names =
    [
        ("bolt", "lightning"),
        ("thnd", "lightning"),
        ("fog0", "fog"),
        ("fogd", "fog"),
        ("rain", "rain"),
        ("snow", "snow"),
        ("sand", "blowing sand"),
        ("soil", "blowing sand"),
        ("dust", "dust"),
        ("dist", "heat haze"),
        ("fire", "embers"),
        ("comt", "comets"),
        ("mete", "meteors"),
        ("auro", "aurora"),
        ("aetr", "aether"),
        ("aeth", "aether"),
        ("hina", "petals"),
        ("bubl", "bubbles"),
        ("wind", "gusts"),
    ];

    public static string FileNameOf(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        return name.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) ? name[..^".avfx".Length] : name;
    }

    public static string? NameOf(string path)
    {
        var name = FileNameOf(path);
        if (!path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) || name.Length < 7 || name[2] != '_')
        {
            return null;
        }

        var stem = name.Substring(3, 4);
        return Array.Find(Names, known => string.Equals(known.Stem, stem, StringComparison.OrdinalIgnoreCase)).Name;
    }

    // "The Churning Mists plays its lightning as an effect with this weather, which can't come with the look."
    public static string? LeftBehind(BorrowableLook look)
    {
        if (look.Effects.Count == 0)
        {
            return null;
        }

        List<string> named = [.. look.Effects.Select(NameOf).OfType<string>().Distinct()];
        var what = named.Count == 0 ? "effects of its own"
            : $"its {Listed(look.Effects.Any(effect => NameOf(effect) is null) ? [.. named, "more"] : named)} {(look.Effects.Count == 1 ? "as an effect" : "as effects")}";
        return $"{look.Zone} plays {what} with this weather, which can't come with the look.";
    }

    private static string Listed(IReadOnlyList<string> words) => words.Count switch
    {
        1 => words[0],
        2 => $"{words[0]} and {words[1]}",
        _ => $"{string.Join(", ", words.Take(words.Count - 1))} and {words[^1]}",
    };
}
