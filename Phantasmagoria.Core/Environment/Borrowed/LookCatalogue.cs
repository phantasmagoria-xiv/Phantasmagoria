namespace Phantasmagoria.Core.Environment.Borrowed;

// One weather of one environment file, named after the first zone that uses the file. Other zones that share the
// file are kept so a search for any of them finds it. Effects are the weather's effect files, which the look itself
// cannot bring and which can only be placed as effects.
public sealed record BorrowableLook(
    string File,
    uint WeatherId,
    string Weather,
    string Zone,
    string Region,
    IReadOnlyList<string> AlsoIn,
    IReadOnlyList<string> Effects)
{
    public string Label => $"{Weather} from {Zone}";

    public string? LeftBehind => WeatherEffects.LeftBehind(this);
}

// A zone as the game's sheets describe it, and the environment file its level names.
public sealed record ZoneWithLooks(string Zone, string Region, string File);

// Every look that can be borrowed, found by the words of a weather, a zone or a region in any order.
public sealed class LookCatalogue
{
    private static readonly char[] Spaces = [' ', '\t', ',', '·'];
    private static readonly string[] Joining = ["from", "in", "at", "of"];

    public LookCatalogue(IReadOnlyList<BorrowableLook> looks) => Looks = looks;

    public IReadOnlyList<BorrowableLook> Looks { get; }

    // Zones are taken in the order given, so whoever builds the catalogue decides which zone names a shared file.
    // A weather without a name in the sheet is left out: it is nothing a host could recognise.
    public static LookCatalogue Build(IEnumerable<ZoneWithLooks> zones, Func<string, IReadOnlyList<EnvWeather>> weathersIn, Func<uint, string?> nameOfWeather)
    {
        var byFile = new Dictionary<string, (ZoneWithLooks First, List<string> Others)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var zone in zones)
        {
            if (string.IsNullOrWhiteSpace(zone.Zone) || string.IsNullOrWhiteSpace(zone.File))
            {
                continue;
            }

            if (byFile.TryGetValue(zone.File, out var known))
            {
                if (!known.Others.Contains(zone.Zone, StringComparer.OrdinalIgnoreCase) && !string.Equals(known.First.Zone, zone.Zone, StringComparison.OrdinalIgnoreCase))
                {
                    known.Others.Add(zone.Zone);
                }

                continue;
            }

            byFile[zone.File] = (zone, []);
            order.Add(zone.File);
        }

        var looks = new List<BorrowableLook>();
        foreach (var file in order)
        {
            var (first, others) = byFile[file];
            foreach (var weather in weathersIn(file).DistinctBy(weather => weather.WeatherId))
            {
                if (nameOfWeather(weather.WeatherId) is { Length: > 0 } name)
                {
                    looks.Add(new BorrowableLook(file, weather.WeatherId, name, first.Zone, first.Region, others, weather.Effects));
                }
            }
        }

        return new LookCatalogue(looks);
    }

    // Every word must be found somewhere in the look. Weathers whose name begins with what was typed come first,
    // then those where it is the zone's name, then the rest. Ties keep the catalogue's order.
    public IReadOnlyList<BorrowableLook> Search(string? text, int most)
    {
        var words = WordsOf(text);
        if (words.Length == 0)
        {
            return [.. Looks.Take(most)];
        }

        var typed = string.Join(' ', words);
        return
        [
            .. Looks
                .Select((look, index) => (look, index))
                .Where(entry => words.All(word => Mentions(entry.look, word)))
                .OrderBy(entry => Rank(entry.look, typed, words))
                .ThenBy(entry => entry.index)
                .Take(most)
                .Select(entry => entry.look),
        ];
    }

    private static string[] WordsOf(string? text) =>
        [.. (text ?? string.Empty).Split(Spaces, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => !Joining.Contains(word, StringComparer.OrdinalIgnoreCase))];

    private static bool Mentions(BorrowableLook look, string word) =>
        Has(look.Weather, word) || Has(look.Zone, word) || Has(look.Region, word) || look.AlsoIn.Any(zone => Has(zone, word));

    private static int Rank(BorrowableLook look, string typed, string[] words) =>
        look.Weather.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0
        : words.All(word => Has(look.Weather, word)) ? 1
        : look.Zone.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 2
        : 3;

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
}
