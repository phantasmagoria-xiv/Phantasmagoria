namespace Phantasmagoria.Core.Effects;

// What an effect is called on screen. The game names no effect file, so the name is made of what is known about it:
// what kind of thing it is and which abilities or statuses play it. With neither, it is the file name made readable.
public sealed class EffectLabel
{
    public const string Separator = " · ";
    private const int UsersInTheName = 2;
    private const int UsersInTheDetails = 12;
    private const char LastLatinLetter = 'ɏ';

    public EffectLabel(string fileName, string? kind = null, IEnumerable<string>? usedBy = null)
    {
        FileName = fileName;
        Kind = string.IsNullOrWhiteSpace(kind) ? null : kind;
        UsedBy = usedBy?.ToArray() ?? [];
        DisplayName = (Kind, Counted(UsedBy, UsersInTheName, more => $" +{more}")) switch
        {
            (null, null) => Tidied(fileName),
            ({ } known, null) => known,
            (null, { } users) => users,
            ({ } known, { } users) => known + Separator + users,
        };
    }

    public string FileName { get; }

    public string? Kind { get; }

    public IReadOnlyList<string> UsedBy { get; }

    public string DisplayName { get; }

    public bool IsNamed => Kind is not null || UsedBy.Count > 0;

    // The file name and everything that plays the effect, for a tooltip.
    public string Details =>
        Counted(UsedBy, UsersInTheDetails, more => $" and {more} more") is { } users ? $"{FileName}\nUsed by {users}" : FileName;

    // Named effects first, then by name.
    public static Comparison<EffectLabel> NamedFirst { get; } = (one, other) =>
        one.IsNamed != other.IsNamed
            ? other.IsNamed.CompareTo(one.IsNamed)
            : StringComparer.OrdinalIgnoreCase.Compare(one.DisplayName, other.DisplayName) is not 0 and var byName
                ? byName
                : StringComparer.OrdinalIgnoreCase.Compare(one.FileName, other.FileName);

    public static string Tidied(string fileName) =>
        string.Join(' ', fileName.Split(['_', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // Names a player would know come first, and names not written in Latin letters last. Blanks and repeats are dropped.
    public static IReadOnlyList<string> NamesInOrder(IEnumerable<string> playerFacing, IEnumerable<string> others) =>
    [
        .. playerFacing.Select(name => (Name: name.Trim(), Rank: 0))
            .Concat(others.Select(name => (Name: name.Trim(), Rank: 1)))
            .Where(named => named.Name.Length > 0)
            .DistinctBy(named => named.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(named => named.Name.All(letter => letter <= LastLatinLetter) ? named.Rank : 2)
            .Select(named => named.Name),
    ];

    // Every word searched for has to be in the name shown, in the file name or in the name of something that plays the effect.
    public bool Matches(string search)
    {
        foreach (var word in search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Holds(DisplayName, word) && !Holds(FileName, word) && !UsedBy.Any(user => Holds(user, word)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Holds(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static string? Counted(IReadOnlyList<string> names, int most, Func<int, string> andMore) =>
        names.Count == 0 ? null : string.Join(", ", names.Take(most)) + (names.Count > most ? andMore(names.Count - most) : string.Empty);
}
