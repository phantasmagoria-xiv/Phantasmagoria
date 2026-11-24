namespace Phantasmagoria.Core.Environment.Borrowed;

public enum WeatherKind
{
    Clear,
    CloudsAndFog,
    WindAndDust,
    Rain,
    Snow,
    Storms,
    Heat,
    Otherworldly,
}

// One weather as a host thinks of it ("Snow"), with every zone's version of it. The game has a version per
// environment file, and they differ: Coerthas snow is not Empyreum snow.
public sealed record WeatherType(uint Id, string Name, WeatherKind Kind, IReadOnlyList<BorrowableLook> Versions)
{
    public bool Matches(string words) =>
        WeatherTypes.WordsOf(words).All(word =>
            Name.Contains(word, StringComparison.OrdinalIgnoreCase)
            || WeatherTypes.NameOf(Kind).Contains(word, StringComparison.OrdinalIgnoreCase)
            || Versions.Any(version => version.Zone.Contains(word, StringComparison.OrdinalIgnoreCase)
                || version.Region.Contains(word, StringComparison.OrdinalIgnoreCase)
                || version.AlsoIn.Any(zone => zone.Contains(word, StringComparison.OrdinalIgnoreCase))));
}

// The version of a weather taken when a host does not pick one, and why, in words a host can check.
public sealed record SuggestedVersion(BorrowableLook Look, string Why);

// Every weather the game draws somewhere, sorted into kinds a host would look under. The sheet has no kinds, so they
// are told from the name. A name nothing matches is one of the otherworldly ones, which is where most of those land.
public static class WeatherTypes
{
    private static readonly (string Word, WeatherKind Kind)[] Kinds =
    [
        ("umbral", WeatherKind.Otherworldly),
        ("moon", WeatherKind.Otherworldly),
        ("clear", WeatherKind.Clear),
        ("fair", WeatherKind.Clear),
        ("thunder", WeatherKind.Storms),
        ("storm", WeatherKind.Storms),
        ("levin", WeatherKind.Storms),
        ("electric", WeatherKind.Storms),
        ("eruption", WeatherKind.Storms),
        ("snow", WeatherKind.Snow),
        ("blizzard", WeatherKind.Snow),
        ("diamond dust", WeatherKind.Snow),
        ("rain", WeatherKind.Rain),
        ("shower", WeatherKind.Rain),
        ("rough seas", WeatherKind.Rain),
        ("hot spell", WeatherKind.Heat),
        ("heat", WeatherKind.Heat),
        ("cloud", WeatherKind.CloudsAndFog),
        ("fog", WeatherKind.CloudsAndFog),
        ("mist", WeatherKind.CloudsAndFog),
        ("gloom", WeatherKind.CloudsAndFog),
        ("louring", WeatherKind.CloudsAndFog),
        ("overcast", WeatherKind.CloudsAndFog),
        ("smoke", WeatherKind.CloudsAndFog),
        ("wind", WeatherKind.WindAndDust),
        ("gale", WeatherKind.WindAndDust),
        ("dust", WeatherKind.WindAndDust),
        ("sand", WeatherKind.WindAndDust),
    ];

    private static readonly char[] Spaces = [' ', '\t', ',', '·'];

    public static WeatherKind KindOf(string name) =>
        Array.Find(Kinds, known => name.Contains(known.Word, StringComparison.OrdinalIgnoreCase)) is { Word: not null } found
            ? found.Kind
            : WeatherKind.Otherworldly;

    public static string NameOf(WeatherKind kind) => kind switch
    {
        WeatherKind.Clear => "Clear",
        WeatherKind.CloudsAndFog => "Clouds and fog",
        WeatherKind.WindAndDust => "Wind and dust",
        WeatherKind.Rain => "Rain",
        WeatherKind.Snow => "Snow",
        WeatherKind.Storms => "Storms",
        WeatherKind.Heat => "Heat",
        _ => "Umbral, otherworldly and special",
    };

    // One entry per weather, by kind and then name. A weather the sheet names twice (two rows, one name) is one
    // entry to a host, kept under the row the first version uses.
    public static IReadOnlyList<WeatherType> Of(LookCatalogue catalogue) =>
    [
        .. catalogue.Looks
            .GroupBy(look => look.Weather, StringComparer.OrdinalIgnoreCase)
            .Select(versions => new WeatherType(versions.First().WeatherId, versions.First().Weather, KindOf(versions.Key), [.. versions]))
            .OrderBy(type => type.Kind)
            .ThenBy(type => type.Name, StringComparer.OrdinalIgnoreCase),
    ];

    public static IReadOnlyList<WeatherType> Search(IReadOnlyList<WeatherType> types, string? words) =>
        WordsOf(words).Length == 0 ? types : [.. types.Where(type => type.Matches(words!))];

    // Taken in order: this zone's own file, whose light and colours match the place already. Then a zone of the same
    // region. Then the version the most zones share, which is the weather as the game usually draws it.
    public static SuggestedVersion? Suggest(WeatherType type, string? hereFile, string? hereRegion)
    {
        if (type.Versions.Count == 0)
        {
            return null;
        }

        if (hereFile is not null && type.Versions.FirstOrDefault(look => string.Equals(look.File, hereFile, StringComparison.OrdinalIgnoreCase)) is { } own)
        {
            return new SuggestedVersion(own, "This zone's own version, from its environment file.");
        }

        if (!string.IsNullOrEmpty(hereRegion) && type.Versions.FirstOrDefault(look => string.Equals(look.Region, hereRegion, StringComparison.OrdinalIgnoreCase)) is { } near)
        {
            return new SuggestedVersion(near, $"From {near.Zone}, in {hereRegion} like this zone, so its light should sit well here.");
        }

        if (type.Versions.Count == 1)
        {
            return new SuggestedVersion(type.Versions[0], $"{type.Versions[0].Zone} is the only place with {type.Name}.");
        }

        var shared = type.Versions.MaxBy(look => look.AlsoIn.Count)!;
        return shared.AlsoIn.Count == 0
            ? new SuggestedVersion(type.Versions[0], $"From {type.Versions[0].Zone}, where the game first lists {type.Name}.")
            : new SuggestedVersion(shared, $"From {shared.Zone}, the version {shared.AlsoIn.Count + 1} zones share, so it's {type.Name} as the game usually draws it.");
    }

    // The suggested version first, then the rest in the catalogue's order.
    public static IReadOnlyList<BorrowableLook> VersionsOf(WeatherType type, SuggestedVersion? suggested) =>
        suggested is null ? type.Versions : [suggested.Look, .. type.Versions.Where(look => look != suggested.Look)];

    // The region of the zone whose environment file this is, when the catalogue knows the file.
    public static string? RegionOf(LookCatalogue catalogue, string? file) =>
        file is null ? null : catalogue.Looks.FirstOrDefault(look => string.Equals(look.File, file, StringComparison.OrdinalIgnoreCase))?.Region;

    internal static string[] WordsOf(string? text) =>
        (text ?? string.Empty).Split(Spaces, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
